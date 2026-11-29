using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EMS.BLL.Services.Location
{
    public class GeoHelper
    {
        private const double EarthRadius = 6371000;

        public static double CalculateDistance(
            double lat1, double lon1,
            double lat2, double lon2)
        {
            if (!HasValidCoordinates(lat1, lon1) || !HasValidCoordinates(lat2, lon2))
                return double.NaN;

            var dLat = ToRadians(lat2 - lat1);
            var dLon = ToRadians(lon2 - lon1);

            var a =
                Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(lat1)) *
                Math.Cos(ToRadians(lat2)) *
                Math.Sin(dLon / 2) *
                Math.Sin(dLon / 2);

            a = Math.Clamp(a, 0d, 1d);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

            return EarthRadius * c;
        }

        public static bool HasValidCoordinates(double latitude, double longitude)
        {
            return double.IsFinite(latitude) && double.IsFinite(longitude)
                && latitude >= -90 && latitude <= 90
                && longitude >= -180 && longitude <= 180;
        }

        public static bool IsWithinRadius(
            double latitude,
            double longitude,
            double centerLatitude,
            double centerLongitude,
            int allowedRadiusMeters)
        {
            if (allowedRadiusMeters <= 0
                || !HasValidCoordinates(latitude, longitude)
                || !HasValidCoordinates(centerLatitude, centerLongitude))
            {
                return false;
            }

            return CalculateDistance(latitude, longitude, centerLatitude, centerLongitude)
                <= allowedRadiusMeters;
        }

        private static double ToRadians(double angle)
        {
            return angle * Math.PI / 180;
        }
    }
}
