using System.Text.Json.Serialization;

namespace Web.Server.Enums
{
    /// <summary>
    /// The two directions a railroad's timetable uses on a subdivision, whichever way the track runs.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum TimetableDirection
    {
        /// <summary>Trains are northbound or southbound.</summary>
        NorthSouth,

        /// <summary>Trains are eastbound or westbound.</summary>
        EastWest
    }
}
