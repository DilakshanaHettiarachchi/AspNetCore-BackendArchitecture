namespace SharedDomain.ViewModels
{
    public abstract class BaseViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string VerificationToken { get; set; } = string.Empty;
        public string RequestVersion { get; set; } = string.Empty;
    }
}
