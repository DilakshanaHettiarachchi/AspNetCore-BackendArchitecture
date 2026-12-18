namespace SharedDomain.Entities;

public partial class Application
{
    public string Id { get; set; } = null!;

    public string Code { get; set; } = null!;

    public string Nic { get; set; } = null!;

    public string NameWithInitials { get; set; } = null!;

    public DateOnly Dob { get; set; }

    public string Phone { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string Address { get; set; } = null!;

    public int OccupationId { get; set; }

    public DateTime CreatedAt { get; set; }

    public byte[] Rawversion { get; set; } = null!;

    public virtual Occupation Occupation { get; set; } = null!;
}
