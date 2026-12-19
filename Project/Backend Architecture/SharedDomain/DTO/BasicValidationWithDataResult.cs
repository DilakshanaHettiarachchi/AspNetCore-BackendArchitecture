namespace SharedDomain.DTO
{
    public record BasicValidationWithDataResult<T> : BasicValidationResult
    {
        public T? Data { get; init; }

        public static BasicValidationWithDataResult<T> Success(T data, string message = "Valid") =>
            new() { IsValid = true, Data = data, Message = message };

        public new static BasicValidationWithDataResult<T> Failure(string message) =>
            new() { IsValid = false, Data = default, Message = message };
    }

    public record BasicValidationResult
    {
        public bool IsValid { get; init; }
        public string Message { get; init; } = string.Empty;

        public static BasicValidationResult Success(string message = "Valid") =>
            new() { IsValid = true, Message = message };

        public static BasicValidationResult Failure(string message) =>
            new() { IsValid = false, Message = message };
    }
}
