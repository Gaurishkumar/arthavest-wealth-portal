using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Common;
using WealthPortal.Domain.Documents;
using static WealthPortal.UnitTests.Domain.TestData;

namespace WealthPortal.UnitTests.Domain;

public class ProductApplicationTests
{
    [Fact]
    public void Happy_path_records_every_step_in_history()
    {
        var a = UnderReview();
        a.Approve(OfficerId, Profile(), AllVerified(), "Looks good", Now);

        Assert.Equal(ApplicationStatus.Approved, a.Status);
        Assert.Equal(
            [ApplicationStatus.Draft, ApplicationStatus.Submitted, ApplicationStatus.UnderReview, ApplicationStatus.Approved],
            a.History.Select(h => h.ToStatus));
        Assert.Equal(Now, a.DecidedAt);
    }

    [Theory]
    [InlineData(49_999)]
    [InlineData(500_001)]
    public void Amount_outside_range_is_refused(decimal amount) =>
        AssertCode("amount_out_of_range", () => ProductApplication.CreateDraft("R", CustomerId, Loan(), amount, 24, null, Now));

    [Theory]
    [InlineData(null)]
    [InlineData(11)]
    [InlineData(61)]
    public void Tenure_outside_range_is_refused(int? tenure) =>
        AssertCode("tenure_out_of_range", () => ProductApplication.CreateDraft("R", CustomerId, Loan(), 100_000m, tenure, null, Now));

    [Fact]
    public void Inactive_product_cannot_be_applied_for()
    {
        var product = Loan();
        product.SetActive(false);
        AssertCode("product_inactive", () => ProductApplication.CreateDraft("R", CustomerId, product, 100_000m, 24, null, Now));
    }

    [Fact]
    public void Submit_lists_missing_documents()
    {
        var ex = AssertCode("documents_missing", () => Draft().Submit(Profile(), [Document(DocumentType.IdentityProof)], Now));
        Assert.Contains("address proof", ex.Message);
    }

    [Fact]
    public void Rejected_document_counts_as_missing()
    {
        var rejected = Document(DocumentType.AddressProof);
        rejected.Reject(OfficerId, "Blurred image", Now);
        AssertCode("documents_missing", () => Draft().Submit(Profile(), [Document(DocumentType.IdentityProof), rejected], Now));
    }

    [Fact]
    public void Submit_accepts_documents_that_are_not_verified_yet()
    {
        var a = Draft();
        a.Submit(Profile(), [Document(DocumentType.IdentityProof), Document(DocumentType.AddressProof)], Now);
        Assert.Equal(ApplicationStatus.Submitted, a.Status);
    }

    [Fact]
    public void Ineligible_customer_sees_all_reasons_at_once()
    {
        var ex = AssertCode("not_eligible", () => Draft().Submit(Profile(income: 1_000m, birthYear: 2006), AllVerified(), Now));
        Assert.Contains("years old", ex.Message);
        Assert.Contains("₹3,00,000", ex.Message);
    }

    [Fact]
    public void Approve_requires_verified_documents()
    {
        var pending = new List<KycDocument> { Verified(DocumentType.IdentityProof), Document(DocumentType.AddressProof) };
        AssertCode("documents_unverified", () => UnderReview().Approve(OfficerId, Profile(), pending, null, Now));
    }

    [Fact]
    public void Eligibility_is_checked_again_at_approval() =>
        AssertCode("not_eligible", () => UnderReview().Approve(OfficerId, Profile(income: 1_000m), AllVerified(), null, Now));

    [Fact]
    public void Superseded_document_does_not_count()
    {
        var old = Verified(DocumentType.AddressProof);
        old.Supersede();
        AssertCode("documents_unverified", () => UnderReview().Approve(OfficerId, Profile(), [Verified(DocumentType.IdentityProof), old], null, Now));
    }

    [Fact]
    public void Only_the_assigned_officer_can_decide()
    {
        var other = Guid.NewGuid();
        AssertCode("not_assigned", () => UnderReview().Approve(other, Profile(), AllVerified(), null, Now));
        AssertCode("not_assigned", () => UnderReview().Reject(other, "Because reasons", Now));
        AssertCode("not_assigned", () => UnderReview().RequestInfo(other, "More please", Now));
    }

    [Fact]
    public void Another_officer_can_take_over_and_it_is_recorded()
    {
        var a = UnderReview();
        var other = Guid.NewGuid();
        a.AssignTo(other, Now);
        Assert.Equal(other, a.AssignedOfficerId);
        Assert.Equal("Review reassigned", a.History.Last().Note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejection_needs_a_reason_and_leaves_the_application_unchanged(string? reason)
    {
        var a = UnderReview();
        AssertCode("value_required", () => a.Reject(OfficerId, reason, Now));
        Assert.Equal(ApplicationStatus.UnderReview, a.Status);
        Assert.Null(a.DecisionReason);
    }

    [Fact]
    public void Info_request_goes_back_to_the_customer_and_can_be_resubmitted()
    {
        var a = UnderReview();
        a.RequestInfo(OfficerId, "Please upload a clearer copy", Now);
        a.EditTerms(120_000m, 36, "Updated", Now);
        a.Submit(Profile(), AllVerified(), Now);
        Assert.Equal(ApplicationStatus.Submitted, a.Status);
    }

    [Fact]
    public void Submitted_application_cannot_be_edited() =>
        AssertCode("application_locked", () => Submitted().EditTerms(120_000m, 36, null, Now));

    [Fact]
    public void Final_states_allow_nothing()
    {
        var a = UnderReview();
        a.Reject(OfficerId, "Does not meet policy", Now);
        AssertCode("invalid_transition", () => a.Approve(OfficerId, Profile(), AllVerified(), null, Now));
        AssertCode("invalid_transition", () => a.Withdraw(Now));
        AssertCode("invalid_transition", () => a.AssignTo(OfficerId, Now));
    }

    [Fact]
    public void State_machine_has_exactly_the_documented_transitions()
    {
        var all = Enum.GetValues<ApplicationStatus>();
        var allowed = (from f in all from t in all where f.CanMoveTo(t) select $"{f}>{t}").Order().ToList();
        Assert.Equal(new[]
        {
            "Draft>Submitted", "Draft>Withdrawn", "InfoRequired>Submitted", "InfoRequired>Withdrawn",
            "Submitted>UnderReview", "Submitted>Withdrawn", "UnderReview>Approved", "UnderReview>InfoRequired",
            "UnderReview>Rejected", "UnderReview>Withdrawn",
        }.Order(), allowed);
    }

    internal static DomainException AssertCode(string code, Action action)
    {
        var ex = Assert.Throws<DomainException>(action);
        Assert.Equal(code, ex.Code);
        return ex;
    }
}
