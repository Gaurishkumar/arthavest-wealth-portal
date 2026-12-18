using System.Net;
using Microsoft.EntityFrameworkCore;
using static WealthPortal.IntegrationTests.ApiClient;

namespace WealthPortal.IntegrationTests;

[Collection(PortalCollection.Name)]
public class ProfileAndDocumentTests(PortalFixture portal)
{
    [Fact]
    public async Task Profile_is_204_then_saved_with_pan_encrypted_and_masked()
    {
        var customer = await portal.NewCustomerAsync(withProfile: false);
        Assert.Equal(HttpStatusCode.NoContent, (await customer.GetAsync("profile")).StatusCode);

        var pan = RandomPan();
        var saved = await Expect(HttpStatusCode.OK, customer.PutAsync("profile", Profile(pan)));
        Assert.Equal($"{pan[..2]}******{pan[^2..]}", saved.GetProperty("maskedTaxId").GetString());
        Assert.DoesNotContain(pan, saved.GetRawText());

        var raw = await portal.WithDbAsync(db => db.Database
            .SqlQuery<string>($"SELECT TaxIdEncrypted AS [Value] FROM CustomerProfiles WHERE UserId = {customer.UserId}").SingleAsync());
        Assert.StartsWith("v1:", raw);
        Assert.DoesNotContain(pan, raw);
    }

    [Fact]
    public async Task Pan_is_unique_across_customers_and_cannot_be_changed()
    {
        var pan = RandomPan();
        var first = await portal.NewCustomerAsync(withProfile: false);
        await Expect(HttpStatusCode.OK, first.PutAsync("profile", Profile(pan)));
        var second = await portal.NewCustomerAsync(withProfile: false);
        await ExpectError(HttpStatusCode.Conflict, "tax_id_in_use", second.PutAsync("profile", Profile(pan.ToLowerInvariant())));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "tax_id_locked", first.PutAsync("profile", Profile(RandomPan())));
    }

    [Fact]
    public async Task Changing_the_profile_name_changes_the_name_shown_everywhere()
    {
        var customer = await portal.NewCustomerAsync();
        await Expect(HttpStatusCode.OK, customer.PutAsync("profile", Profile(pan: "", fullName: "  Renamed Person ")));

        // The sidebar gets its name from sign-in and refresh, staff screens from the user directory.
        var refreshed = await Expect(HttpStatusCode.OK, customer.RefreshAsync());
        Assert.Equal("Renamed Person", refreshed.GetProperty("user").GetProperty("fullName").GetString());
        var admin = await portal.AdminAsync();
        var listed = await admin.GetOkAsync($"admin/users?search={customer.Email}");
        Assert.Equal("Renamed Person", Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("fullName").GetString());
    }

    [Fact]
    public async Task Upload_download_and_replace()
    {
        var customer = await portal.NewCustomerAsync();
        var first = await Expect(HttpStatusCode.Created, customer.UploadAsync("IdentityProof", fileName: "..\\..\\evil<name>.pdf"));
        Assert.Equal("evilname.pdf", first.GetProperty("fileName").GetString());

        var download = await customer.GetAsync($"documents/{first.GetProperty("id").GetGuid()}/content");
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);

        await Expect(HttpStatusCode.Created, customer.UploadAsync("IdentityProof", fileName: "second.pdf"));
        var current = (await customer.GetOkAsync("documents")).EnumerateArray().ToList();
        Assert.Equal("second.pdf", Assert.Single(current).GetProperty("fileName").GetString());
        Assert.Equal(2, await portal.WithDbAsync(db => db.Documents.CountAsync(d => d.CustomerId == customer.UserId)));
    }

    [Fact]
    public async Task Bad_files_are_refused()
    {
        var customer = await portal.NewCustomerAsync();
        await ExpectError(HttpStatusCode.BadRequest, "validation_failed", customer.UploadAsync("IdentityProof", [0x4D, 0x5A, 0x90, 0x00], "virus.pdf"));
        await ExpectError(HttpStatusCode.BadRequest, "validation_failed", customer.UploadAsync("IdentityProof", "<script>"u8.ToArray(), "page.html"));
        await Expect(HttpStatusCode.BadRequest, customer.UploadAsync("IdentityProof", []));
        await Expect(HttpStatusCode.BadRequest, customer.UploadAsync("NotAType"));
        await Expect(HttpStatusCode.BadRequest, customer.UploadAsync("IdentityProof", fileName: "a." + new string('x', 130)));
        var untyped = new MultipartFormDataContent { { new ByteArrayContent(Pdf), "file", "proof.pdf" } };
        await Expect(HttpStatusCode.BadRequest, customer.Http.PostAsync("/api/v1/documents", untyped));
        var big = new byte[5 * 1024 * 1024 + 1];
        Pdf.CopyTo(big, 0);
        await ExpectError(HttpStatusCode.BadRequest, "validation_failed", customer.UploadAsync("IdentityProof", big));
        Assert.Equal(0, (await customer.GetOkAsync("documents")).GetArrayLength());
    }

    [Fact]
    public async Task Rejected_document_notifies_and_can_be_replaced()
    {
        var customer = await portal.NewCustomerAsync();
        var doc = await Expect(HttpStatusCode.Created, customer.UploadAsync("AddressProof"));
        var officer = await portal.OfficerAsync();
        var path = $"review/documents/{doc.GetProperty("id").GetGuid()}";
        await Expect(HttpStatusCode.OK, officer.PostAsync($"{path}/reject", new { reason = "Address is not readable" }));
        await ExpectError(HttpStatusCode.UnprocessableEntity, "document_already_reviewed", officer.PostAsync($"{path}/verify"));
        Assert.Equal("Rejected", (await customer.GetOkAsync("documents"))[0].GetProperty("status").GetString());
        await Expect(HttpStatusCode.Created, customer.UploadAsync("AddressProof"));
        Assert.Equal("Pending", (await customer.GetOkAsync("documents"))[0].GetProperty("status").GetString());
        await ExpectError(HttpStatusCode.UnprocessableEntity, "document_superseded", officer.PostAsync($"{path}/verify"));
    }

    [Fact]
    public async Task Audit_rows_cannot_be_changed_even_with_direct_sql()
    {
        await portal.NewCustomerAsync();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => portal.WithDbAsync(db => db.Database.ExecuteSqlAsync($"DELETE FROM AuditEntries")));
        Assert.Contains("cannot be changed", ex.ToString());
        await Assert.ThrowsAnyAsync<Exception>(() => portal.WithDbAsync(db => db.Database.ExecuteSqlAsync($"UPDATE AuditEntries SET Action = 'x'")));
    }

    [Fact]
    public async Task Notifications_can_be_read_one_by_one_and_all_at_once()
    {
        var customer = await portal.NewCustomerAsync();
        await customer.SubmittedApplicationAsync();
        var list = await customer.GetOkAsync("notifications");
        Assert.Equal(1, (await customer.GetOkAsync("notifications/unread-count")).GetProperty("count").GetInt32());
        var id = list.GetProperty("items")[0].GetProperty("id").GetGuid();
        var stranger = await portal.NewCustomerAsync();
        await Expect(HttpStatusCode.NotFound, stranger.PostAsync($"notifications/{id}/read"));
        await Expect(HttpStatusCode.NoContent, customer.PostAsync($"notifications/{id}/read"));
        Assert.Equal(0, (await customer.GetOkAsync("notifications/unread-count")).GetProperty("count").GetInt32());
        await Expect(HttpStatusCode.NoContent, customer.PostAsync("notifications/read-all"));
    }
}
