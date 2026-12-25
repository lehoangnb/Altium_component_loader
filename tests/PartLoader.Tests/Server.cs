using System.Net;
using System.Net.Http;
using System.Text;

namespace PartLoader.Tests;

/// <summary>Stands in for the server and remembers what it was asked.</summary>
sealed class Server(Func<string, (HttpStatusCode, byte[])> answer) : HttpMessageHandler
{
    public List<(string Url, string? Account)> Asked { get; } = [];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken cancel)
    {
        var url = r.RequestUri.AbsoluteUri;
        Asked.Add((url, r.Headers.Authorization?.Parameter));
        var (status, body) = answer(url);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
    }

    public static (HttpStatusCode, byte[]) Ok(string text) => (HttpStatusCode.OK, Encoding.UTF8.GetBytes(text));
}
