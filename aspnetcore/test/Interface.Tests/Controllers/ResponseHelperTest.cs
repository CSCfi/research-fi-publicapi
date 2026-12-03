using CSC.PublicApi.ElasticService;
using CSC.PublicApi.Interface.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CSC.PublicApi.Interface.Tests.Controllers;

public class ResponseHelperTest
{
    [Fact]
    public void PaginationHeaders_ReplaceSingleValuesAndPreserveExistingLinks()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("example.com");
        context.Response.Headers["x-page-size"] = "old";
        context.Response.Headers["link"] = "<https://example.com/other>; rel=\"related\"";

        ResponseHelper.AddPaginationResponseHeaders(context, new SearchResult(1, 10, 20));

        context.Response.Headers["x-page-size"].ToString().Should().Be("10");
        context.Response.Headers["link"].Should().HaveCount(2);
        context.Response.Headers["link"][0].Should().Be("<https://example.com/other>; rel=\"related\"");
        context.Response.Headers["link"][1].Should().Contain("rel=\"next\"");
    }

    [Fact]
    public void SearchAfterHeaders_ReplaceSingleValuesAndPreserveExistingLinks()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("example.com");
        context.Response.Headers["x-next-page-token"] = "old";
        context.Response.Headers["link"] = "<https://example.com/other>; rel=\"related\"";

        ResponseHelper.AddPaginationResponseHeadersSearchAfter(context, new SearchAfterResult(123, 10, 20));

        context.Response.Headers["x-next-page-token"].ToString().Should().Be("123");
        context.Response.Headers["link"].Should().HaveCount(2);
        context.Response.Headers["link"][1].Should().Contain("rel=\"next\"");
    }

    [Fact]
    public void VirtaPaginationHeaders_ReplaceExistingValues()
    {
        var context = new DefaultHttpContext();
        context.Response.Headers["x-current-page"] = "old";
        context.Response.Headers["x-page-size"] = "old";

        ResponseHelper.AddVirtaPaginationResponseHeaders(context, 2, 10);

        context.Response.Headers["x-current-page"].ToString().Should().Be("2");
        context.Response.Headers["x-page-size"].ToString().Should().Be("10");
    }
}
