namespace SharedDomain.Models
{
    public class PagedResult<T>
    {
        public int TotalPageCount { get; set; }
        public int PageSize { get; set; }
        public int CurrentPageNumber { get; set; }
        public IEnumerable<T> Items { get; set; } = [];
        public string Description { get; set; } = "No";

        public void UpdateDescription()
        {
            Description = TotalPageCount == 0
                ? "No records found"
                : $"Page {CurrentPageNumber} of {TotalPageCount}";
        }
    }
}
