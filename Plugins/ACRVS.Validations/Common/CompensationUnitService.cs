using System;

namespace ACRVS.Validations.Common
{
    internal static class CompensationUnitService
    {
        // Create a normalized key for comparison
        public static string GetKey(
            string hotel,
            string reservationNumber)
        {
            // Stop if Hotel or Reservation Number is missing
            if (string.IsNullOrWhiteSpace(hotel) ||
                string.IsNullOrWhiteSpace(reservationNumber))
            {
                throw new ArgumentException(
                    "Hotel and Reservation Number are required.");
            }

            // Remove surrounding spaces and ignore case
            string cleanHotel =
                hotel.Trim().ToLowerInvariant();

            string cleanReservation =
                reservationNumber.Trim().ToLowerInvariant();

            // Combine both values into one key
            return cleanHotel + "|" + cleanReservation;
        }

        // Check whether two complaints have the same unit
        public static bool IsSameUnit(
            string hotel1,
            string reservation1,
            string hotel2,
            string reservation2)
        {
            string firstKey =
                GetKey(hotel1, reservation1);

            string secondKey =
                GetKey(hotel2, reservation2);

            return firstKey == secondKey;
        }
    }
}