CREATE PROCEDURE [mock].[usp_BulkInsertApplicatiuons]
    @Batch [mock].[ApplicationRegisterBatchType] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @TotalRows INT = (SELECT COUNT(1) FROM @Batch);
    DECLARE @InsertedCount INT = 0;

    DECLARE @FailedRecords TABLE
    (
        [RowIndex]   INT          NOT NULL PRIMARY KEY CLUSTERED,
        [NIC]        VARCHAR(20)  NOT NULL,
        [FailReason] VARCHAR(50)  NOT NULL
    );

    WITH RankedBatch AS
    (
        SELECT 
            b.*,
            ROW_NUMBER() OVER (PARTITION BY b.[NIC] ORDER BY b.[RowIndex] ASC) AS NicDupRank
        FROM @Batch b
    )
    INSERT INTO @FailedRecords ([RowIndex], [NIC], [FailReason])
    SELECT 
        rb.[RowIndex],
        rb.[NIC],
        CASE 
            WHEN rb.NicDupRank > 1     THEN 'BATCH_DUPLICATE_NIC'
            WHEN pNic.[Id] IS NOT NULL THEN 'NIC_ALREADY_EXISTS'
            WHEN o.[Id] IS NULL        THEN 'INVALID_OCCUPATION_ID'
        END AS [FailReason]
    FROM RankedBatch rb
    LEFT JOIN [mock].[Application] pNic WITH (NOLOCK)   -- <-- Added 'pNic' here
        ON pNic.[NIC] = rb.[NIC]
    LEFT JOIN [mock].[Occupation] o WITH (NOLOCK)
        ON o.[Id] = rb.[AppliedOccupationId]
    WHERE rb.NicDupRank > 1
       OR pNic.[Id] IS NOT NULL
       OR o.[Id] IS NULL;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO [mock].[Application]
        (
            [Id],
            [Code],
            [NIC],
            [NameWithInitials],
            [DOB],
            [Phone],
            [Email],
            [Address],
            [OccupationId]
        )
        SELECT 
            b.[Id],
            CONCAT('APPl-', RIGHT(CONCAT('00000000', NEXT VALUE FOR [mock].[Seq_ApplicationCode]), 8)),
            b.[NIC],
            b.[NameWithInitials],
            b.[DOB],
            b.[Phone],
            b.[Email],
            b.[Address],
            b.[AppliedOccupationId]
        FROM @Batch b
        WHERE NOT EXISTS (
            SELECT 1 
            FROM @FailedRecords f 
            WHERE f.[RowIndex] = b.[RowIndex]
        );

        SET @InsertedCount = @@ROWCOUNT;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH

    -- Result Set 1: Summary
    SELECT 
        @TotalRows AS [TotalSubmitted],
        @InsertedCount AS [InsertedCount],
        (@TotalRows - @InsertedCount) AS [FailedCount];

    -- Result Set 2: Failed NICs & Reasons
    SELECT 
        [RowIndex],
        [NIC],
        [FailReason]
    FROM @FailedRecords
    ORDER BY [RowIndex] ASC;
END;
GO