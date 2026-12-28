using System.ComponentModel;
using System.Net;
using System.Net.Http;
using KillerPDF.Services;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>The update check: what GitHub answers in; a newer release or none out. GitHub's API refuses a busy
/// network after 60 questions an hour, and then the release page answers.</summary>
public sealed class UpdateCheckTests
{
    private const string Api = "https://api.github.com/repos/SteveTheKiller/KillerPDF/releases/latest",
        Page = "https://github.com/SteveTheKiller/KillerPDF/releases/latest", Tag = "https://github.com/SteveTheKiller/KillerPDF/releases/tag/";

    [Theory]
    [InlineData(null, "v2.0.2", "v2.0.2")]
    [InlineData(null, "v2.0.1", null)]
    [InlineData(HttpStatusCode.Forbidden, Tag + "v2.0.2", "v2.0.2")]
    [InlineData(HttpStatusCode.TooManyRequests, Tag + "2.0.2", "2.0.2")]
    [InlineData(HttpStatusCode.Forbidden, Tag + "v2.0.1", null)]
    [InlineData(HttpStatusCode.Forbidden, Tag + "v2.0.3-beta", null)]
    [InlineData(HttpStatusCode.Forbidden, "https://github.com/Someone/KillerPDF/releases/tag/v2.0.2", null)]
    [InlineData(HttpStatusCode.Forbidden, "https://github.com.example.test/SteveTheKiller/KillerPDF/releases/tag/v2.0.2", null)]
    public async Task TheReleasePageAnswersWhenTheApiRefuses(HttpStatusCode? refusal, string answer, string? offered)
    {
        var network = new GitHub(refusal, answer);
        UpdateService.Handler = network;
        try { Assert.Equal(offered, await UpdateService.CheckAsync(new Version(2, 0, 1, 0))); }
        finally { UpdateService.Handler = null; }
        Assert.Equal(refusal is null ? [Api] : [Api, Page], network.Asked);
    }

    [Fact]
    public void TheHelpersExitCodeStaysANumberAndACancelStaysTheUsersAnswer()
    {
        Assert.Equal(1625, Assert.IsType<UpdateHelperException>(TrustedUpdate.FailureFor(1625)).ExitCode);
        Assert.Equal(1223, Assert.IsType<Win32Exception>(TrustedUpdate.FailureFor(1223)).NativeErrorCode);
    }

    private sealed class GitHub(HttpStatusCode? refusal, string answer) : HttpMessageHandler
    {
        internal List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            HttpResponseMessage response;
            if (Asked.Count == 1)
                response = new HttpResponseMessage(refusal ?? HttpStatusCode.OK) { Content = new StringContent("{\"tag_name\":\"" + answer + "\"}") };
            else
            {
                response = new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location = new Uri(answer);
            }
            return Task.FromResult(response);
        }
    }
}
