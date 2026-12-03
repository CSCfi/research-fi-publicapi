using System.Linq;
using System.Threading.Tasks;
using CSC.PublicApi.Interface.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CSC.PublicApi.Interface.Tests.Middleware;

public class CorrelationIdMiddlewareTest
{
    private const string CorrelationIdHeader = "x-correlation-id";
    private readonly CorrelationIdMiddleware _middleware;

    public CorrelationIdMiddlewareTest()
    {
        async Task RequestDelegate(HttpContext ctx)
        {
            await Task.CompletedTask;
        }

        var loggerMock = new Mock<ILogger<CorrelationIdMiddleware>>();
        _middleware = new CorrelationIdMiddleware(RequestDelegate, loggerMock.Object);

    }

    [Fact]
    public async Task ShouldAddCorrelationIdToContext_WhenDoesNotExist()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();

        // Act
        await _middleware.InvokeAsync(httpContext);

        // Assert
        var correlationId = httpContext.Items.SingleOrDefault(x => x.Key as string == CorrelationIdHeader);

        correlationId.Should().NotBeNull();
        correlationId.Value.Should().NotBe(default);
    }

    [Fact]
    public async Task ShouldUseExistingCorrelationId_WhenRequestContainsIt()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[CorrelationIdHeader] = "123";

        // Act
        await _middleware.InvokeAsync(httpContext);

        // Assert
        var correlationId = httpContext.Items.SingleOrDefault(x => x.Key as string == CorrelationIdHeader);

        correlationId.Should().NotBeNull();
        correlationId.Value.Should().Be("123");
    }

    [Fact]
    public async Task ShouldReplaceExistingResponseHeader()
    {
        using var server = new TestServer(new WebHostBuilder()
            .Configure(app =>
            {
                app.UseMiddleware<CorrelationIdMiddleware>();
                app.Run(context =>
                {
                    context.Response.Headers[CorrelationIdHeader] = "old";
                    return Task.CompletedTask;
                });
            }));
        using var client = server.CreateClient();
        client.DefaultRequestHeaders.Add(CorrelationIdHeader, "123");

        using var response = await client.GetAsync("/");

        response.EnsureSuccessStatusCode();
        response.Headers.GetValues(CorrelationIdHeader).Should().Equal("123");
    }

    [Fact]
    public async Task ShouldGenerateCorrelationId_WhenRequestHeaderIsEmpty()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[CorrelationIdHeader] = "";

        await _middleware.InvokeAsync(httpContext);

        var correlationId = httpContext.Items[CorrelationIdHeader] as string;
        System.Guid.TryParse(correlationId, out _).Should().BeTrue();
    }
}