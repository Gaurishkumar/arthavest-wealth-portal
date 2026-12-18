using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Products;

namespace WealthPortal.UnitTests.Domain;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    public static readonly Guid CustomerId = Guid.NewGuid();
    public static readonly Guid OfficerId = Guid.NewGuid();

    public static Product Loan(params DocumentType[] documents) => Product.Create(new ProductDefinition(
        "PL", "Loan", ProductCategory.Loan, "Tagline", "Description", 10m, "rate",
        50_000m, 500_000m, 21, 60, 300_000m, new TenureRange(12, 60),
        documents.Length == 0 ? [DocumentType.IdentityProof, DocumentType.AddressProof] : documents));

    public static CustomerProfile Profile(decimal income = 900_000m, int birthYear = 1995) => CustomerProfile.Create(
        CustomerId,
        new ProfileDetails("Ira Sharma", new DateOnly(birthYear, 11, 26), "9876543210", "1 Road", "Pune", "Maharashtra",
            "411001", EmploymentType.Salaried, income, RiskAppetite.Moderate),
        "abcde1234f", v => "hash:" + v, Now);

    public static KycDocument Document(DocumentType type) => KycDocument.Upload(
        CustomerId, type, "file.pdf", "application/pdf", 10, Guid.NewGuid().ToString(), "sha", Now);

    public static KycDocument Verified(DocumentType type)
    {
        var d = Document(type);
        d.Verify(OfficerId, Now);
        return d;
    }

    public static List<KycDocument> AllVerified() => [Verified(DocumentType.IdentityProof), Verified(DocumentType.AddressProof)];

    public static ProductApplication Draft() =>
        ProductApplication.CreateDraft("AV-2026-000001", CustomerId, Loan(), 100_000m, 24, "Home repair", Now);

    public static ProductApplication Submitted()
    {
        var a = Draft();
        a.Submit(Profile(), AllVerified(), Now);
        return a;
    }

    public static ProductApplication UnderReview()
    {
        var a = Submitted();
        a.AssignTo(OfficerId, Now);
        return a;
    }
}
