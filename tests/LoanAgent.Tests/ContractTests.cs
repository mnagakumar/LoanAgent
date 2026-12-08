using LoanAgent.Contracts;

namespace LoanAgent.Tests;

public sealed class ContractTests
{
    [Fact]
    public void TriageRequestStoresApplicantData()
    {
        var request = new TriageRequest("A-1001", 8500, 450000, 740, "Purchase");
        Assert.Equal("A-1001", request.ApplicantId);
        Assert.Equal(740, request.CreditScore);
    }
}
