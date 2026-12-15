using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turnero.Web;

namespace Turnero.Test;

public class ForwardedHeadersTests
{
    [Theory]
    [InlineData("10.0.1.10", "203.0.113.42", "203.0.113.42", "https")]
    [InlineData("10.0.1.10", "192.0.2.5, 203.0.113.42", "203.0.113.42", "https")]
    [InlineData("10.0.1.11", "203.0.113.42", "10.0.1.11", "http")]
    [InlineData("198.51.100.10", "203.0.113.42", "198.51.100.10", "http")]
    public async Task ProcessesHeadersOnlyFromTrustedProxy(
        string proxyIp, string forwardedFor, string expectedIp, string expectedScheme)
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHeadersConfiguration.Configure(options);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(proxyIp);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("example.test");
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers["X-Forwarded-Host"] = "untrusted.test";

        var reachedNext = false;
        var middleware = new ForwardedHeadersMiddleware(
            next: nextContext =>
            {
                reachedNext = true;
                Assert.Equal(IPAddress.Parse(expectedIp), nextContext.Connection.RemoteIpAddress);
                Assert.Equal(expectedScheme, nextContext.Request.Scheme);
                Assert.Equal("example.test", nextContext.Request.Host.Value);
                return Task.CompletedTask;
            },
            loggerFactory: NullLoggerFactory.Instance,
            options: Options.Create(options));

        await middleware.Invoke(context);

        Assert.True(reachedNext);
    }
}
