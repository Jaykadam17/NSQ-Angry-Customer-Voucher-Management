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

        internal static class CustomerTier
        {
            public const int Standard = 911760000;
            public const int Premium = 911760001;
        }

        internal static class DecisionType
        {
            public const int Approve = 1;
            public const int Reject = 2;
            public const int SendBack = 3;
            public const int OverrideApprove = 4;
            public const int CancelVoucher = 5;
            public const int CloseAsSuperseded = 6;
            public const int RetryIssuance = 7;
            public const int CloseAsOther = 8;
            public const int Reopen = 9;
        }

        internal static class OverrideSeverity
        {
            public const int Moderate = 1;
            public const int Major = 2;
            public const int Critical = 3;
        }

        internal static class VoucherStatus
        {
            public const int PendingApproval = 911760000;
            public const int Rejected = 911760001;
            public const int Issued = 911760002;
            public const int Expired = 911760003;
            public const int Cancelled = 911760004;
        }

        internal static class ComplaintChannel
        {
            public const int Phone = 911760000;
            public const int Email = 911760001;
            public const int Chat = 911760002;
            public const int SocialMedia = 911760003;

        }

        internal static class ClosureReason
        {
            public const int VoucherIssued = 911760000;
            public const int VoucherRejected = 911760001;
            public const int NotEligible = 911760002;
            public const int Duplicate = 911760003;
            public const int SupersededByMoreSevereIncident = 911760004;
            public const int Other = 911760005;
        }

        internal static class ApprovalDecision
        {
            public const int Pending = 911760000;
            public const int Approved = 911760001;
            public const int Rejected = 911760002;
            public const int SentBack = 911760003;
        }
        internal static class ComplaintStatus
        {
            public const int Draft = 911760000;
            public const int Submitted = 911760001;
            public const int UnderReview = 911760002;
            public const int InfoRequested = 911760003;
            public const int Approved = 911760004;
            public const int Rejected = 911760005;
            public const int Closed = 911760006;
        }
    }
}