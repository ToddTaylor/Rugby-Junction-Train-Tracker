using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Web.Server.Entities
{
    /// <summary>
    /// The map settings a user chose in the menu, one row per user. A null setting was never chosen, so the web
    /// client uses its default.
    /// </summary>
    public class UserSettings : EntityBase
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int UserId { get; set; }

        public bool? TrainsBetweenBeaconsVisible { get; set; }

        public string? TrainsBetweenBeaconsColor { get; set; }

        public bool? MilepostsVisible { get; set; }

        public bool? DefectDetectorsVisible { get; set; }

        /// <summary>
        /// Owner codes of the railroads whose tracks are highlighted. Empty means the user chose none.
        /// </summary>
        public List<string>? SelectedRailroads { get; set; }

        public string? MapTheme { get; set; }

        public string? HourFormat { get; set; }

        // Navigation
        public User? User { get; set; }
    }
}
