using System.ComponentModel.DataAnnotations;

namespace SharedDomain.ViewModels
{
    public class ApplicationRegisterViewModel : BaseViewModel
    {
        [Required(ErrorMessage = "NIC number is required.")]
        [StringLength(12, MinimumLength = 10, ErrorMessage = "Enter a valid Sri Lankan NIC (10 or 12 characters).")]
        [RegularExpression(@"^(?:\d{9}[vVxX]|\d{12})$", ErrorMessage = "Invalid NIC format (e.g., 199716200123 or 971620123V).")]
        public string NIC { get; set; } = string.Empty;

        [Required(ErrorMessage = "Name with initials is required.")]
        [StringLength(128, MinimumLength = 3, ErrorMessage = "Name must be between 3 and 128 characters.")]
        public string NameWithInitials { get; set; } = string.Empty;

        [Required(ErrorMessage = "Date of birth is required.")]
        [DataType(DataType.Date)]
        public DateOnly? DOB { get; set; }

        [Required(ErrorMessage = "Phone number is required.")]
        [StringLength(20, MinimumLength = 9, ErrorMessage = "Enter a valid phone number.")]
        [RegularExpression(@"^(?:\+94|0)?7\d{8}$", ErrorMessage = "Invalid Sri Lankan mobile number (e.g., 0771234567).")]
        public string Phone { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email address is required.")]
        [StringLength(128, ErrorMessage = "Email cannot exceed 128 characters.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Address is required.")]
        [StringLength(256, MinimumLength = 5, ErrorMessage = "Address must be between 5 and 256 characters.")]
        public string Address { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please select a occupation.")]
        public string OccupationId { get; set; } = string.Empty;
    }
}
