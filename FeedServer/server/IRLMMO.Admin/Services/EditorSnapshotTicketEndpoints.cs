using System.Net.Http.Headers;

namespace IRLMMO.Admin.Services;

public static class EditorSnapshotTicketEndpoints
{
    public static IEndpointRouteBuilder MapEditorSnapshotTickets(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/editor/snapshot/pull", Redeem)
            .AllowAnonymous();
        endpoints.MapPost("/editor/world", ForwardWorld).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(4*1024*1024));
        endpoints.MapPost("/editor/feed/{action}", FeedUpload.Handle).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(FeedUpload.Block));
        return endpoints;
    }

    // Only the separately issued publishing code goes to the fixed API destination.
    private static async Task<IResult> ForwardWorld(HttpContext context,
        Microsoft.Extensions.Options.IOptions<IRLMMO.Admin.Options.AdminApiOptions> options,CancellationToken ct)
    {
        var incoming=context.Request;
        context.Response.Headers.CacheControl="no-store";
        var key=incoming.Headers["X-World-Key"].ToString();
        if(key.Length!=64 || !key.All(Uri.IsHexDigit))return Results.Unauthorized();
        if(!incoming.HasJsonContentType() || incoming.ContentLength is not (>0 and <=4*1024*1024))
            return Results.BadRequest(new {message="Send a JSON review up to 4 MiB."});
        using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
        {
            MaxResponseContentBufferSize=32*1024*1024,Timeout=TimeSpan.FromSeconds(75)
        };
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(new Uri(options.Value.BaseUrl),"/api/editor/world"));
        request.Headers.Add("X-World-Key",key);
        request.Content=new StreamContent(incoming.Body);
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
        request.Content.Headers.ContentLength=incoming.ContentLength;
        using var result=await client.SendAsync(request,ct);
        context.Response.StatusCode=(int)result.StatusCode;
        return Results.Bytes(await result.Content.ReadAsByteArrayAsync(ct),"application/json");
    }

    private static IResult Redeem(HttpContext context, EditorSnapshotTickets tickets)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header) ||
            !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
            return Results.Unauthorized();

        var content = tickets.Redeem(header.Parameter, DateTimeOffset.UtcNow);
        return content is null ? Results.Unauthorized() : Results.Bytes(content, "application/json");
    }
}
