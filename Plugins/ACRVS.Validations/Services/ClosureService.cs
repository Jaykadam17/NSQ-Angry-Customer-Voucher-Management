using ACRVS.Validations.Common;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;

namespace ACRVS.Validations.Services
{
    // V32: close a complaint as Superseded by More Severe Incident.
    internal class ClosureService
    {
        private const int Closed = OptionSetValues.ComplaintStatus.Closed;
        private const string SupersededBy = "rjp_supersededby";
        private const string SupersedingComplaint = "rjp_supersedingcomplaint";
        private const string Comments = "rjp_comments"; // verify logical name
        private const string VoucherLookup = "rjp_voucher";
        private const string SupervisorTeamName = "RJP Supervisor"; // team that carries the Supervisor role

        private readonly IOrganizationService _service;

        public ClosureService(IOrganizationService service)
        {
            _service = service;
        }

        public void CloseAsSuperseded(Guid complaintId, Guid supersedingId, bool writeDecisionRow = true)
        {
            Entity current = _service.Retrieve(
                LogicalNames.Complaint, complaintId,
                new ColumnSet(LogicalNames.ComplaintStatus, "rjp_closurereason", LogicalNames.ComplaintNumber));

            // Idempotent: already closed for this reason, do nothing and write no second row.
            OptionSetValue status = current.GetAttributeValue<OptionSetValue>(LogicalNames.ComplaintStatus);
            OptionSetValue reason = current.GetAttributeValue<OptionSetValue>("rjp_closurereason");
            if (status != null && status.Value == Closed && reason != null &&
                reason.Value == OptionSetValues.ClosureReason.SupersededByMoreSevereIncident)
            {
                return;
            }

            VoucherService vouchers = new VoucherService(_service);

            if (vouchers.Find(complaintId, OptionSetValues.VoucherStatus.Issued) != null)
            {
                throw new InvalidPluginExecutionException(
                    "Cancel the issued voucher before closing this complaint as superseded.");
            }

            Entity pending = vouchers.Find(complaintId, OptionSetValues.VoucherStatus.PendingApproval);
            if (pending != null)
            {
                Entity reject = new Entity(LogicalNames.Voucher, pending.Id);
                reject[LogicalNames.VoucherStatus] = new OptionSetValue(OptionSetValues.VoucherStatus.Rejected);
                _service.Update(reject);
            }

            Entity close = new Entity(LogicalNames.Complaint, complaintId);
            close[LogicalNames.ComplaintStatus] = new OptionSetValue(Closed);
            close["rjp_closurereason"] =
                new OptionSetValue(OptionSetValues.ClosureReason.SupersededByMoreSevereIncident);
            close[SupersededBy] = new EntityReference(LogicalNames.Complaint, supersedingId);
            _service.Update(close);

            if (writeDecisionRow)
            {
                WriteSystemDecision(complaintId, supersedingId, pending);
            }
            SendSupervisorEmail(complaintId, current, supersedingId);
        }

        // One email activity to the Supervisor team naming both complaints.
        // A missing team never blocks the closure.
        private void SendSupervisorEmail(Guid complaintId, Entity closed, Guid supersedingId)
        {
            // A team is not a reliable email recipient, so address its members.
            QueryExpression teamQuery = new QueryExpression("team") { TopCount = 1 };
            teamQuery.Criteria.AddCondition("name", ConditionOperator.Equal, SupervisorTeamName);
            EntityCollection teams = _service.RetrieveMultiple(teamQuery);
            if (teams.Entities.Count == 0) return;

            QueryExpression memberQuery = new QueryExpression("teammembership")
            {
                ColumnSet = new ColumnSet("systemuserid")
            };
            memberQuery.Criteria.AddCondition("teamid", ConditionOperator.Equal, teams.Entities[0].Id);
            EntityCollection members = _service.RetrieveMultiple(memberQuery);
            if (members.Entities.Count == 0) return;

            Entity superseding = _service.Retrieve(
                LogicalNames.Complaint, supersedingId, new ColumnSet(LogicalNames.ComplaintNumber));
            string closedNumber = closed.GetAttributeValue<string>(LogicalNames.ComplaintNumber) ?? complaintId.ToString();
            string higherNumber = superseding.GetAttributeValue<string>(LogicalNames.ComplaintNumber) ?? supersedingId.ToString();

            Entity[] recipients = members.Entities
                .Select(m =>
                {
                    Entity party = new Entity("activityparty");
                    party["partyid"] = new EntityReference("systemuser", m.GetAttributeValue<Guid>("systemuserid"));
                    return party;
                })
                .ToArray();

            Entity email = new Entity("email");
            email["subject"] = "Complaint " + closedNumber + " closed as Superseded";
            email["description"] =
                "Complaint " + closedNumber + " was closed automatically as Superseded by More Severe Incident. " +
                "Complaint " + higherNumber + " has a higher severity for the same compensation unit.";
            email["to"] = recipients;
            email["regardingobjectid"] = new EntityReference(LogicalNames.Complaint, complaintId);
            _service.Create(email);
        }

        // One system Decision row recording the automatic closure.
        private void WriteSystemDecision(Guid complaintId, Guid supersedingId, Entity pendingVoucher)
        {
            Entity superseding = _service.Retrieve(
                LogicalNames.Complaint, supersedingId, new ColumnSet(LogicalNames.ComplaintNumber));
            string number = superseding.GetAttributeValue<string>(LogicalNames.ComplaintNumber)
                            ?? supersedingId.ToString();

            Entity decision = new Entity(LogicalNames.ComplaintDecision);
            decision[LogicalNames.ComplaintLookup] = new EntityReference(LogicalNames.Complaint, complaintId);
            decision[LogicalNames.DecisionType] =
                new OptionSetValue(OptionSetValues.DecisionType.CloseAsSuperseded);
            decision[SupersedingComplaint] = new EntityReference(LogicalNames.Complaint, supersedingId);
            decision[Comments] =
                "Closed automatically: " + number +
                " has a higher severity for the same compensation unit.";
            if (pendingVoucher != null)
            {
                decision[VoucherLookup] = new EntityReference(LogicalNames.Voucher, pendingVoucher.Id);
            }

            _service.Create(decision);
        }
    }
}