using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ACRVS.Validations.Common
{
    internal class ConfigKeys
    {
    }
}
﻿namespace ACRVS.Validations.Common
{
    internal static class ConfigKeys
    {
        public const string DelayMinorBelowHours =
            "DELAY_MINOR_BELOW_HOURS";

        public const string DelayModerateMaxHours =
            "DELAY_MODERATE_MAX_HOURS";

        public const string RoomAlternateOffered =
            "ROOM_ALTERNATE_OFFERED";

        public const string RoomNoAlternate =
            "ROOM_NO_ALTERNATE";

        public const string VoucherValidityDays =
            "VOUCHER_VALIDITY_DAYS";

        public const string FollowUpDueDays =
            "FOLLOWUP_DUE_DAYS";

        public const string HistoryWindowMonths =
            "HISTORY_WINDOW_MONTHS";

        public const string MaxVouchersInWindow =
            "MAX_VOUCHERS_IN_WINDOW";

        public const string AmountBandPositionPercent =
            "AMOUNT_BAND_POSITION_PERCENT";

        public const string AmountRoundTo =
            "AMOUNT_ROUND_TO";

        public const string BandModerate =
            "BAND_MODERATE";

        public const string BandMajor =
            "BAND_MAJOR";

        public const string BandCritical =
            "BAND_CRITICAL";
    }
}
