using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Web.Server.Entities
{
    public class AmtrakPollingConfiguration : EntityBase
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        [Range(AmtrakPollingLimits.MinIntervalSeconds, AmtrakPollingLimits.MaxIntervalSeconds)]
        public int PollIntervalSeconds { get; set; } = AmtrakPollingLimits.DefaultIntervalSeconds;
    }

    /// <summary>
    /// Bounds for how often the Amtraker feed is polled. Amtrak trains report GPS every few minutes and
    /// Amtraker refreshes its copy about every 3 minutes, and it is a free community service, so polling
    /// faster than <see cref="MinIntervalSeconds"/> adds load without newer positions.
    /// </summary>
    public static class AmtrakPollingLimits
    {
        public const int MinIntervalSeconds = 15;
        public const int MaxIntervalSeconds = 1800;
        public const int DefaultIntervalSeconds = 30;
    }
}
