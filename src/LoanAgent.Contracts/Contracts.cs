namespace LoanAgent.Contracts;

public enum CaseStatus { Draft, Verifying, AwaitingUnderwriter, Approved, Declined, RejectedPacket }

public sealed record TriageRequest(
    string ApplicantId,
    decimal MonthlyIncome,
    decimal RequestedAmount,
    int CreditScore,
    string LoanPurpose);

public sealed record TriageResult(
    string CaseId,
    CaseStatus Status,
    string Summary,
    IReadOnlyList<string> RecommendedTasks,
    EligibilityDecision Eligibility,
    decimal EstimatedMonthlyPayment);

public sealed record EligibilityDecision(
    bool Eligible,
    string RuleVersion,
    IReadOnlyList<string> Reasons);

public sealed record AuditEntry(
    string Actor,
    string Action,
    DateTimeOffset Timestamp,
    string Details);
