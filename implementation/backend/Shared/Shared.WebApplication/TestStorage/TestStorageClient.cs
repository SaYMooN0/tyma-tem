using System.Net;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;

namespace Shared.WebApplication.TestStorage;

public sealed class TestStorageClient(HttpClient client)
{
    public async Task<PublishedTestSummary?> GetSettings(TestId testId, CancellationToken ct) {
        using var response = await client.GetAsync($"/internal/tests/{testId.Value}/settings", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var summary = await response.Content.ReadFromJsonAsync<PublishedTestSummary>(AppJson.Options, ct);
        if (summary is not { IsOk: true } || summary.TestId != testId)
            throw new HttpRequestException("The test summary is invalid.");
        return summary;
    }

    public async Task<VariantBatchResponse> Generate(TestId testId, Guid batch, int count, CancellationToken ct) {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(client.Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/tests/{testId.Value}/variants") {
            Content = JsonContent.Create(new VariantBatchRequest(batch, count), options: AppJson.Options)
        };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<VariantBatchResponse>(AppJson.Options, limit.Token);
        if (result is not { IsOk: true, Variants: not null } || result.Variants.Length != count || result.Variants.Any(v => v.TestId != testId)
            || result.Variants.Select(v => v.VariantId).Distinct().Count() != count)
            throw new HttpRequestException("The generated batch is invalid.");
        return result;
    }
}