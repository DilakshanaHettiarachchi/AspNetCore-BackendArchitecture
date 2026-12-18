namespace SharedDomain.Entities;

public partial class Occupation
{
    public int Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public bool Enabled { get; set; }

    public bool Deleted { get; set; }

    public DateTime CreatedAt { get; set; }

    public byte[] Rawversion { get; set; } = null!;

    public virtual ICollection<Application> Applications { get; set; } = new List<Application>();
}
