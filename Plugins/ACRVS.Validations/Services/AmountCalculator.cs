using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;
using System;

namespace ACRVS.Validations.Services
{
    internal class AmountCalculator
    {
        private readonly ConfigService _configService;

        public AmountCalculator(
            ConfigService configService)
        {
            _configService = configService
                ?? throw new ArgumentNullException(
                    nameof(configService));
        }

        /// <summary>
        /// Calculates voucher amount based on:
        /// - Complaint severity
        /// - Customer tier
        /// - Configured amount band
        /// - Configured percentage position
        /// - Configured rounding value
        /// </summary>
        public decimal CalculateAmount(
            int severity,
            int customerTier)
        {
            string bandKey =
                GetBandKey(severity);

            Entity bandConfig =
                _configService.Get(bandKey);

            decimal minAmount;
            decimal maxAmount;

            switch (customerTier)
            {
                case OptionSetValues.CustomerTier.Premium:

                    minAmount =
                        GetMoneyValue(
                            bandConfig,
                            LogicalNames.PremiumMin);

                    maxAmount =
                        GetMoneyValue(
                            bandConfig,
                            LogicalNames.PremiumMax);

                    break;

                case OptionSetValues.CustomerTier.Standard:

                    minAmount =
                        GetMoneyValue(
                            bandConfig,
                            LogicalNames.Min);

                    maxAmount =
                        GetMoneyValue(
                            bandConfig,
                            LogicalNames.Max);

                    break;

                default:

                    throw new InvalidPluginExecutionException(
                        "Unsupported customer tier.");
            }

            decimal positionPercentage =
                _configService.GetDecimalValue(
                    ConfigKeys.AmountBandPositionPercent);

            decimal roundTo =
                _configService.GetDecimalValue(
                    ConfigKeys.AmountRoundTo);

            if (roundTo <= 0)
            {
                throw new InvalidPluginExecutionException(
                    "AmountRoundTo configuration must be greater than zero.");
            }

            decimal amount =
                minAmount +
                ((maxAmount - minAmount)
                * (positionPercentage / 100m));

            amount =
                RoundToNearest(
                    amount,
                    roundTo);

            amount =
                Clamp(
                    amount,
                    minAmount,
                    maxAmount);

            return amount;
        }

        /// <summary>
        /// Safely retrieves a Money value from the
        /// configuration record.
        ///
        /// Throws a business exception if the
        /// field is missing or empty.
        /// </summary>
        private static decimal GetMoneyValue(
            Entity entity,
            string attributeName)
        {
            Money money =
                entity.GetAttributeValue<Money>(
                    attributeName);

            if (money == null)
            {
                throw new InvalidPluginExecutionException(
                    $"Configuration value '{attributeName}' is missing.");
            }

            return money.Value;
        }

        /// <summary>
        /// Rounds a value to the nearest configured increment.
        ///
        /// Example:
        /// Value = 2300
        /// RoundTo = 500
        /// Result = 2500
        /// </summary>
        private static decimal RoundToNearest(
            decimal value,
            decimal roundTo)
        {
            return
                Math.Round(
                    value / roundTo,
                    MidpointRounding.AwayFromZero)
                * roundTo;
        }

        /// <summary>
        /// Ensures the calculated amount never falls
        /// outside the configured minimum and maximum range.
        /// </summary>
        private static decimal Clamp(
            decimal value,
            decimal min,
            decimal max)
        {
            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }

        /// <summary>
        /// Maps complaint severity to the
        /// corresponding configuration key.
        /// </summary>
        private static string GetBandKey(int severity)
        {
            switch (severity)
            {
                case OptionSetValues.Severity.Moderate:
                    return ConfigKeys.BandModerate;

                case OptionSetValues.Severity.Major:
                    return ConfigKeys.BandMajor;

                case OptionSetValues.Severity.Critical:
                    return ConfigKeys.BandCritical;

                default:
                    throw new InvalidPluginExecutionException(
                        "Unsupported severity.");
            }
        }
    }
}