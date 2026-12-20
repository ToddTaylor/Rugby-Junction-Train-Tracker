namespace Web.Server.Services
{
    public interface IPassengerRouteShapeStore
    {
        /// <summary>The latest Amtrak schedule data, or <see cref="AmtrakGtfsData.Empty"/> before the first download.</summary>
        AmtrakGtfsData Current { get; }

        void Replace(AmtrakGtfsData data);
    }

    /// <summary>
    /// Holds Amtrak's track lines in memory. Registered as a singleton; <c>AmtrakGtfsRefreshService</c> fills it.
    /// </summary>
    public class PassengerRouteShapeStore : IPassengerRouteShapeStore
    {
        private AmtrakGtfsData _current = AmtrakGtfsData.Empty;

        public AmtrakGtfsData Current => Volatile.Read(ref _current);

        public void Replace(AmtrakGtfsData data)
        {
            ArgumentNullException.ThrowIfNull(data);
            Volatile.Write(ref _current, data);
        }
    }
}
