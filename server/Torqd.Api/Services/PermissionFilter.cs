namespace Torqd.Api.Services;

public static class PermissionFilter
{
    /// <summary>Allows the request when the signed-in user's roles carry any of the given permissions.</summary>
    public static TBuilder RequireAny<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var current = ctx.HttpContext.RequestServices.GetRequiredService<CurrentUser>();
            if (await current.GetAsync() is null) return Results.Unauthorized();
            var perms = await current.PermissionsAsync();
            if (permissions.Length > 0 && !permissions.Any(perms.Contains))
                return Results.Json(new { error = "You don't have permission for this. An Admin can grant it." }, statusCode: 403);
            return await next(ctx);
        });
        return builder;
    }
}
