namespace SharedDomain.DTO
{
    public record AjaxSubmitResponseDTO<T> : AjaxSubmitResponseDTO
    {
        public T? Data { get; set; }
    }
    public record AjaxSubmitResponseDTO
    {
        public int StatusCode { get; set; } = 200;
        public string Message { get; set; } = string.Empty;

    }
}
