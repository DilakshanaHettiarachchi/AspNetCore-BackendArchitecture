namespace SharedDomain.DTO
{
    public record ApplicationRegisterlDTO
    {
        public string Id { get; set; } = string.Empty;
        public string NIC { get; set; } = string.Empty;
        public string NameWithInitials { get; set; } = string.Empty;
        public DateOnly? DOB { get; set; }
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string OccupationId { get; set; } = string.Empty;
        public string RowVersion { get; set; } = string.Empty;
    }

    public readonly record struct ApplicationRegisterlDTOStruct(
        string Id,
        string NIC,
        string NameWithInitials,
        DateOnly DOB,
        string Phone,
        string Email,
        string Address,
        int OccupationId
    );
}
