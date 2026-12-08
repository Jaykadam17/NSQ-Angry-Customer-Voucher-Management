using Microsoft.Xrm.Sdk;

namespace ACRVS.Validations.Common
{
    internal class SeverityEngine
    {
        private readonly ConfigService _configService;

        public SeverityEngine(
            ConfigService configService)
        {
            _configService = configService;
        }

        /// <summary>
        /// Calculates the complaint severity based on Incident Type
        /// and related complaint information.
        /// </summary>
        public int CalculateSeverity(
            Entity complaint)
        {
            if (complaint == null)
            {
                throw new InvalidPluginExecutionException(
                    "Complaint data is missing.");
            }

            OptionSetValue incidentType =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.IncidentType);

            if (incidentType == null)
            {
                throw new InvalidPluginExecutionException(
                    "Incident Type is required.");
            }

            switch (incidentType.Value)
            {
                case OptionSetValues.IncidentType.DelayedCheckIn:
                    return CalculateDelayedCheckInSeverity(
                        complaint);

                case OptionSetValues.IncidentType.RoomNotAvailable:
                    return CalculateRoomUnavailableSeverity(
                        complaint);

                default:
                    throw new InvalidPluginExecutionException(
                        "Unsupported Incident Type.");
            }
        }

        /// <summary>
        /// Calculates severity for Delayed Check-In incidents
        /// using configured threshold values.
        /// </summary>
        private int CalculateDelayedCheckInSeverity(
            Entity complaint)
        {
            decimal? delay =
                complaint.GetAttributeValue<decimal?>(
                    LogicalNames.CheckInDelay);

            if (!delay.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    "Check-In Delay is required.");
            }

            if (delay.Value < 0)
            {
                throw new InvalidPluginExecutionException(
                    "Check-In Delay cannot be negative.");
            }

            decimal minorThreshold =
                _configService.GetDecimalValue(
                    ConfigKeys.DelayMinorBelowHours);

            decimal moderateThreshold =
                _configService.GetDecimalValue(
                    ConfigKeys.DelayModerateMaxHours);

            if (minorThreshold < 0 ||
                moderateThreshold < 0)
            {
                throw new InvalidPluginExecutionException(
                    "Severity configuration contains invalid threshold values.");
            }

            if (minorThreshold >= moderateThreshold)
            {
                throw new InvalidPluginExecutionException(
                    "Severity threshold configuration is invalid.");
            }

            if (delay.Value < minorThreshold)
            {
                return OptionSetValues.Severity.Minor;
            }

            if (delay.Value <= moderateThreshold)
            {
                return OptionSetValues.Severity.Moderate;
            }

            return OptionSetValues.Severity.Major;
        }

        /// <summary>
        /// Calculates severity for Room Not Available incidents.
        /// </summary>
        private int CalculateRoomUnavailableSeverity(
            Entity complaint)
        {
            OptionSetValue alternateOffered =
                complaint.GetAttributeValue<OptionSetValue>(
                    LogicalNames.AlternateOffered);

            if (alternateOffered == null)
            {
                throw new InvalidPluginExecutionException(
                    "Equal-or-Better Alternate Offered is required.");
            }

            if (alternateOffered.Value ==
                OptionSetValues.AlternateOffered.Yes)
            {
                return GetSeverityFromConfig(
                    ConfigKeys.RoomAlternateOffered);
            }

            if (alternateOffered.Value ==
                OptionSetValues.AlternateOffered.No)
            {
                return GetSeverityFromConfig(
                    ConfigKeys.RoomNoAlternate);
            }

            throw new InvalidPluginExecutionException(
                "Invalid Equal-or-Better Alternate Offered value.");
        }

        private int GetSeverityFromConfig(
            string configKey)
        {
            Entity config =
                _configService.Get(configKey);

            OptionSetValue severity =
                config.GetAttributeValue<OptionSetValue>(
                    LogicalNames.Severity);

            if (severity == null)
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration key '{configKey}' is missing a severity value.");
            }

            return severity.Value;
        }
    }
}