namespace Web.Server.Services
{
    /// <summary>
    /// Small-distance geometry for moving passenger trains along a track line.
    /// </summary>
    public static class GeoMath
    {
        public const double EarthRadiusMiles = 3958.8;
        public const double MetersPerMile = 1609.344;
        private const double EarthRadiusMeters = EarthRadiusMiles * MetersPerMile;

        public static double DistanceMiles(double lat1, double lon1, double lat2, double lon2)
        {
            var dLat = ToRadians(lat2 - lat1);
            var dLon = ToRadians(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return EarthRadiusMiles * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        /// <summary>
        /// Projects a point onto the segment A-B. Returns how far along the segment the closest point is (0 to 1),
        /// its distance from the point in meters, and the segment's compass bearing in degrees.
        /// Uses a flat projection around the point, which is accurate for the short segments of a track line.
        /// </summary>
        public static (double T, double DistanceMeters, double BearingDegrees) ProjectOntoSegment(
            double lat, double lon, double aLat, double aLon, double bLat, double bLon)
        {
            var metersPerDegreeLat = EarthRadiusMeters * Math.PI / 180;
            var metersPerDegreeLon = metersPerDegreeLat * Math.Cos(ToRadians(lat));

            var ax = (aLon - lon) * metersPerDegreeLon;
            var ay = (aLat - lat) * metersPerDegreeLat;
            var bx = (bLon - lon) * metersPerDegreeLon;
            var by = (bLat - lat) * metersPerDegreeLat;

            var dx = bx - ax;
            var dy = by - ay;
            var lengthSquared = dx * dx + dy * dy;

            var t = lengthSquared == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / lengthSquared, 0, 1);
            var cx = ax + t * dx;
            var cy = ay + t * dy;
            var bearing = (Math.Atan2(dx, dy) * 180 / Math.PI + 360) % 360;

            return (t, Math.Sqrt(cx * cx + cy * cy), bearing);
        }

        /// <summary>The compass bearing from one point to another, 0 to 360. Accurate over the distances between beacons.</summary>
        public static double BearingDegrees(double fromLat, double fromLon, double toLat, double toLon)
        {
            var east = (toLon - fromLon) * Math.Cos(ToRadians((fromLat + toLat) / 2));
            return (Math.Atan2(east, toLat - fromLat) * 180 / Math.PI + 360) % 360;
        }

        /// <summary>The smaller angle between two compass bearings, 0 to 180.</summary>
        public static double AngleBetween(double bearing1, double bearing2)
        {
            var diff = Math.Abs(bearing1 - bearing2) % 360;
            return diff > 180 ? 360 - diff : diff;
        }

        /// <summary>Compass bearing for a heading name such as "Northbound", or null when unknown.</summary>
        public static double? BearingFromHeading(string? heading)
        {
            return (heading ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "NORTHBOUND" => 0,
                "NORTHEASTBOUND" => 45,
                "EASTBOUND" => 90,
                "SOUTHEASTBOUND" => 135,
                "SOUTHBOUND" => 180,
                "SOUTHWESTBOUND" => 225,
                "WESTBOUND" => 270,
                "NORTHWESTBOUND" => 315,
                _ => null
            };
        }

        private static double ToRadians(double degrees) => degrees * Math.PI / 180;
    }
}
