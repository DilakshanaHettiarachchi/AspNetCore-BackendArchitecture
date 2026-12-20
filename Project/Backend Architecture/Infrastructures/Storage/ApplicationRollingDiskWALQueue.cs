using SharedDomain.DTO;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using System.Threading.Channels;

namespace Infrastructures.Storage
{
    public sealed class ApplicationRollingDiskWALQueue : IAsyncDisposable
    {
        private readonly string _walDirectory;
        private readonly Channel<ApplicationRegisterlDTOStruct> _ingestBuffer;
        private readonly Task _diskWriterTask;
        private readonly CancellationTokenSource _cts = new();
        private long _activeWriteSegmentId;
        private long _activeWriteOffset;
        private long _currentReadSegmentId;
        private long _currentReadOffset;
        private readonly string _cursorFilePath;
        private const long MaxSegmentBytes = 16 * 1024 * 1024; // 16 MB per segment file (~80,000 records)

        public ApplicationRollingDiskWALQueue(string walPath)
        {
            _walDirectory = walPath;
            Directory.CreateDirectory(_walDirectory);
            _cursorFilePath = Path.Combine(_walDirectory, "reader.cursor");

            // Ultra-fast in-memory staging buffer before sequential disk flush
            _ingestBuffer = Channel.CreateBounded<ApplicationRegisterlDTOStruct>(new BoundedChannelOptions(100_000)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

            // Start the parallel Sequential Disk Writer loop
            _diskWriterTask = Task.Run(() => DiskWriterLoopAsync(_cts.Token));
        }

        public bool TryEnqueue(in ApplicationRegisterlDTOStruct record)
        {
            return _ingestBuffer.Writer.TryWrite(record);
        }

        private async Task DiskWriterLoopAsync(CancellationToken ct)
        {
            byte[] writeBuffer = ArrayPool<byte>.Shared.Rent(65_536); // 64KB Sequential Write Chunk
            byte[] singleRecordScratch = ArrayPool<byte>.Shared.Rent(4096);

            FileStream? currentStream = OpenWriteSegment(_activeWriteSegmentId);

            try
            {
                var reader = _ingestBuffer.Reader;

                while (await reader.WaitToReadAsync(ct))
                {
                    int bufferPos = 0;

                    // Drain available records into the 64KB chunk
                    while (reader.TryRead(out var record))
                    {
                        int payloadLen = SerializeRecord(singleRecordScratch.AsSpan(4), in record);
                        BinaryPrimitives.WriteInt32LittleEndian(singleRecordScratch.AsSpan(0, 4), payloadLen);
                        int totalLen = 4 + payloadLen;

                        // Flush 64KB chunk to disk if full
                        if (bufferPos + totalLen > writeBuffer.Length)
                        {
                            await currentStream.WriteAsync(writeBuffer.AsMemory(0, bufferPos), ct);
                            Interlocked.Add(ref _activeWriteOffset, bufferPos);
                            bufferPos = 0;

                            // Roll over to a new segment file if current segment >= 16MB
                            if (Volatile.Read(ref _activeWriteOffset) >= MaxSegmentBytes)
                            {
                                await currentStream.FlushAsync(ct);
                                await currentStream.DisposeAsync();

                                long nextSeg = Interlocked.Increment(ref _activeWriteSegmentId);
                                Interlocked.Exchange(ref _activeWriteOffset, 0);
                                currentStream = OpenWriteSegment(nextSeg);
                            }
                        }

                        singleRecordScratch.AsSpan(0, totalLen).CopyTo(writeBuffer.AsSpan(bufferPos));
                        bufferPos += totalLen;
                    }

                    // Flush remaining bytes in the 64KB chunk immediately so Reader can pick them up
                    if (bufferPos > 0)
                    {
                        await currentStream.WriteAsync(writeBuffer.AsMemory(0, bufferPos), ct);
                        await currentStream.FlushAsync(ct);
                        Interlocked.Add(ref _activeWriteOffset, bufferPos);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (currentStream is not null)
                {
                    await currentStream.FlushAsync(CancellationToken.None);
                    await currentStream.DisposeAsync();
                }
                ArrayPool<byte>.Shared.Return(writeBuffer);
                ArrayPool<byte>.Shared.Return(singleRecordScratch);
            }
        }

        public async Task<(int Count, long SegmentId, long NextOffset)> ReadBatchAsync(ApplicationRegisterlDTOStruct[] targetBuffer, int maxBatchSize, CancellationToken ct)
        {
            int count = 0;
            long segId = _currentReadSegmentId;
            long offset = _currentReadOffset;

            byte[] lenHeader = new byte[4];
            byte[] scratch = ArrayPool<byte>.Shared.Rent(4096);

            try
            {
                while (count < maxBatchSize)
                {
                    long activeSeg = Volatile.Read(ref _activeWriteSegmentId);
                    long activeOff = Volatile.Read(ref _activeWriteOffset);

                    string segPath = GetSegmentPath(segId);
                    if (!File.Exists(segPath)) break;

                    // If reading the active segment, do not read past what the writer has flushed
                    long readableLimit = (segId == activeSeg) ? activeOff : new FileInfo(segPath).Length;

                    if (offset >= readableLimit)
                    {
                        // If writer moved on to a newer segment, finish current segment and advance
                        if (segId < activeSeg)
                        {
                            segId++;
                            offset = 0;
                            continue;
                        }
                        break; // Caught up to real-time write head
                    }

                    // Open with FileShare.ReadWrite -> NEVER locks the writer!
                    await using var fs = new FileStream(
                        segPath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite,
                        bufferSize: 65_536,
                        FileOptions.Asynchronous | FileOptions.SequentialScan);

                    fs.Seek(offset, SeekOrigin.Begin);

                    while (count < maxBatchSize && offset < readableLimit)
                    {
                        int hRead = await ReadExactAsync(fs, lenHeader, ct);
                        if (hRead < 4) break;

                        int payloadLen = BinaryPrimitives.ReadInt32LittleEndian(lenHeader);
                        if (scratch.Length < payloadLen)
                        {
                            ArrayPool<byte>.Shared.Return(scratch);
                            scratch = ArrayPool<byte>.Shared.Rent(payloadLen);
                        }

                        int bRead = await ReadExactAsync(fs, scratch.AsMemory(0, payloadLen), ct);
                        if (bRead < payloadLen) break;

                        targetBuffer[count++] = DeserializeRecord(scratch.AsSpan(0, payloadLen));
                        offset += 4 + payloadLen;
                    }
                }

                return (count, segId, offset);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }

        public async Task CommitBatchAsync(long newSegmentId, long newOffset, CancellationToken ct)
        {
            long oldSegmentId = _currentReadSegmentId;
            _currentReadSegmentId = newSegmentId;
            _currentReadOffset = newOffset;

            // Persist 16-byte cursor (SegmentId + Offset)
            byte[] cursor = new byte[16];
            BinaryPrimitives.WriteInt64LittleEndian(cursor.AsSpan(0, 8), newSegmentId);
            BinaryPrimitives.WriteInt64LittleEndian(cursor.AsSpan(8, 8), newOffset);
            await File.WriteAllBytesAsync(_cursorFilePath, cursor, ct);

            // Delete any completed older segment files automatically (Zero disk bloat!)
            for (long s = oldSegmentId; s < newSegmentId; s++)
            {
                string oldFile = GetSegmentPath(s);
                if (File.Exists(oldFile))
                {
                    try { File.Delete(oldFile); } catch { /* Will be cleaned on next cycle */ }
                }
            }
        }

        private FileStream OpenWriteSegment(long segmentId)
        {
            string path = GetSegmentPath(segmentId);
            var fs = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite, // Allows parallel reader without locking!
                bufferSize: 65_536,
                FileOptions.Asynchronous);

            Interlocked.Exchange(ref _activeWriteOffset, fs.Length);
            return fs;
        }

        private string GetSegmentPath(long segmentId) => Path.Combine(_walDirectory, $"wal_{segmentId:D8}.bin");

        //private void InitializeSegments()
        //{
        //    if (File.Exists(_cursorFilePath))
        //    {
        //        byte[] bytes = File.ReadAllBytes(_cursorFilePath);
        //        if (bytes.Length == 16)
        //        {
        //            _currentReadSegmentId = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(0, 8));
        //            _currentReadOffset = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(8, 8));
        //        }
        //    }

        //    var existingFiles = Directory.GetFiles(_walDirectory, "wal_*.bin")
        //        .Select(f => long.Parse(Path.GetFileNameWithoutExtension(f).AsSpan(4)))
        //        .OrderBy(id => id)
        //        .ToList();

        //    if (existingFiles.Count > 0)
        //    {
        //        _activeWriteSegmentId = existingFiles[^1];
        //        if (_currentReadSegmentId == 0) _currentReadSegmentId = existingFiles[0];
        //    }
        //    else
        //    {
        //        _activeWriteSegmentId = 1;
        //        _currentReadSegmentId = 1;
        //        _currentReadOffset = 0;
        //    }
        //}

        public async ValueTask DisposeAsync()
        {
            _ingestBuffer.Writer.TryComplete();
            await _diskWriterTask;
            _cts.Dispose();
        }
        private static int WriteString(Span<byte> dest, string value)
        {
            int byteCount = Encoding.UTF8.GetByteCount(value);
            BinaryPrimitives.WriteUInt16LittleEndian(dest[..2], (ushort)byteCount);
            Encoding.UTF8.GetBytes(value, dest.Slice(2, byteCount));
            return 2 + byteCount;
        }

        private static string ReadString(ReadOnlySpan<byte> src, ref int pos)
        {
            ushort len = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(pos, 2));
            pos += 2;
            string val = Encoding.UTF8.GetString(src.Slice(pos, len));
            pos += len;
            return val;
        }

        private static async Task<int> ReadExactAsync(Stream stream, Memory<byte> buffer, CancellationToken ct)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer[total..], ct);
                if (read == 0) break;
                total += read;
            }
            return total;
        }

        private static int SerializeRecord(Span<byte> dest, in ApplicationRegisterlDTOStruct r)
        {
            int pos = 0;
            pos += WriteString(dest[pos..], r.Id);
            pos += WriteString(dest[pos..], r.NIC);
            pos += WriteString(dest[pos..], r.NameWithInitials);
            BinaryPrimitives.WriteInt32LittleEndian(dest.Slice(pos, 4), r.DOB.DayNumber); pos += 4;
            pos += WriteString(dest[pos..], r.Phone);
            pos += WriteString(dest[pos..], r.Email);
            pos += WriteString(dest[pos..], r.Address);
            BinaryPrimitives.WriteInt32LittleEndian(dest.Slice(pos, 4), r.OccupationId); pos += 4;
            return pos;
        }

        private static ApplicationRegisterlDTOStruct DeserializeRecord(ReadOnlySpan<byte> src)
        {
            int pos = 0;
            string id = ReadString(src, ref pos);
            string nic = ReadString(src, ref pos);
            string name = ReadString(src, ref pos);
            var dob = DateOnly.FromDayNumber(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(pos, 4))); pos += 4;
            string phone = ReadString(src, ref pos);
            string email = ReadString(src, ref pos);
            string address = ReadString(src, ref pos);
            int occId = BinaryPrimitives.ReadInt32LittleEndian(src.Slice(pos, 4));
            return new ApplicationRegisterlDTOStruct(id, nic, name, dob, phone, email, address, occId);
        }
    }
}
