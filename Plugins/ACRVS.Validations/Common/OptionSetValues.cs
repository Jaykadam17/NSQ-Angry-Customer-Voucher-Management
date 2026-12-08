namespace ACRVS.Validations.Common
{
    internal static class OptionSetValues
    {
        internal static class Satisfaction
        {
            public const int Satisfied = 100000000;
            public const int Neutral = 100000001;
            public const int Dissatisfied = 100000002;
        }

        internal static class IncidentType
        {
            public const int DelayedCheckIn = 911760000;

            public const int RoomNotAvailable = 911760001;
        }

        internal static class Severity
        {
            public const int Minor = 1;

            public const int Moderate = 2;

            public const int Major = 3;

            public const int Critical = 4;
        }

        internal static class AlternateOffered
        {
            public const int Yes = 911760000;
            public const int No = 911760001;
        }
    }
}