using System.ComponentModel.DataAnnotations;

namespace Web.Server.DTOs
{
    /// <summary>
    /// A user's map settings. When read, null means the user never chose that setting. When saved, null leaves the
    /// setting as it is, so a device only sends what was changed on it.
    /// </summary>
    public class UserSettingsDTO : IValidatableObject
    {
        private const int MaxRailroadCodeLength = 20;

        public bool? TrainsBetweenBeaconsVisible { get; set; }

        /// <summary>
        /// A color the web client offers (mapSettings.ts). It is a name because each map theme has its own shade of it.
        /// </summary>
        [AllowedValues(null, "white", "sand", "amber", "violet", "teal", "rose")]
        public string? TrainsBetweenBeaconsColor { get; set; }

        public bool? MilepostsVisible { get; set; }

        public bool? DefectDetectorsVisible { get; set; }

        [MaxLength(100)]
        public List<string>? SelectedRailroads { get; set; }

        [AllowedValues(null, "dark", "light")]
        public string? MapTheme { get; set; }

        [AllowedValues(null, "24", "12")]
        public string? HourFormat { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (SelectedRailroads?.Any(code => string.IsNullOrWhiteSpace(code) || code.Length > MaxRailroadCodeLength) == true)
            {
                yield return new ValidationResult("A railroad code is empty or too long.", [nameof(SelectedRailroads)]);
            }
        }
    }
}
