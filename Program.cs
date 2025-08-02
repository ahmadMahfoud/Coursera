using Microsoft.AspNetCore.Mvc;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();



// ...existing code...
var blogs = new Dictionary<int, Blogs>
{
    {1, new Blogs { Title = "First Blog", Content = "This is the content of the first blog." }},
    {2, new Blogs { Title = "Second Blog", Content = "This is the content of the second blog." }},
    {3, new Blogs { Title = "Third Blog", Content = "This is the content of the third blog." }}
};
var app = builder.Build();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SimpleTokenValidationMiddleware>();
app.UseMiddleware<RequestResponseLoggingMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}



// app.Use(async (context, neyxt) =>
// {
//     var requestCounterService = context.RequestServices.GetRequiredService<RequestCounterService>();
//     requestCounterService.IncrementRequestCount(context.Request.Path);
//     context.Response.Headers.Append("X-Request-Count", requestCounterService.GetCount(context.Request.Path).ToString());
//     await next.Invoke();
// });
app.MapGet("/blogs", (string? search) =>
{
    try
    {
        var filteredBlogs = string.IsNullOrWhiteSpace(search)
            ? blogs.Values.ToList()
            : blogs.Values.Where(b =>
                (b.Title?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (b.Content?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            ).ToList();
        return Results.Ok(filteredBlogs);
    }
    catch (Exception ex)
    {
        return Results.Problem($"An unexpected error occurred: {ex.Message}");
    }
});


app.MapGet("/blogs/{id:int}", (int id) =>
{
    try
    {
        if (blogs.TryGetValue(id, out var blog))
        {
            return Results.Ok(blog);
        }
        return Results.NotFound($"Blog ID {id} not found.");
    }
    catch (Exception ex)
    {
        return Results.Problem($"An unexpected error occurred: {ex.Message}");
    }
});

app.MapPost("/blogs", (Blogs blog) =>
{
    try
    {
        if (blog == null || string.IsNullOrWhiteSpace(blog.Title) || string.IsNullOrWhiteSpace(blog.Content))
        {
            return Results.BadRequest("Blog title and content cannot be empty.");
        }

        var newId = blogs.Keys.Max() + 1;
        blogs[newId] = blog;
        return Results.Created($"/blogs/{newId}", blog);
    }
    catch (Exception ex)
    {
        return Results.Problem($"An unexpected error occurred: {ex.Message}");
    }
});
// ...existing code...
app.MapPut("/blogs/{id:int}", (int id, Blogs blog) =>
{
    try
    {
        if (!blogs.ContainsKey(id))
        {
            return Results.NotFound($"Blog ID {id} not found.");
        }

        if (blog == null || string.IsNullOrWhiteSpace(blog.Title) || string.IsNullOrWhiteSpace(blog.Content))
        {
            return Results.BadRequest("Blog title and content cannot be empty.");
        }

        blogs[id] = blog;
        return Results.Ok(blog);
    }
    catch (Exception ex)
    {
        return Results.Problem($"An unexpected error occurred: {ex.Message}");
    }
});
app.MapGet("/throw", () =>
{
    throw new Exception("This is a test exception!");
});
app.MapDelete("/blogs/{id:int}", (int id) =>
{
    try
    {
        if (!blogs.ContainsKey(id))
        {
            return Results.NotFound($"Blog ID {id} not found.");
        }
        if (blogs.Remove(id))
        {
            return Results.NoContent();
        }
        return Results.NotFound();
    }
    catch (Exception ex)
    {
        return Results.Problem($"An unexpected error occurred: {ex.Message}");
    }
});

app.Run();


public class Blogs
{
    public string? Title { get; set; }
    public string? Content { get; set; }
}


public class RequestResponseLoggingMiddleware
{
    private readonly RequestDelegate _next;

    public RequestResponseLoggingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Log request
        Console.WriteLine($"[Request] {context.Request.Method} {context.Request.Path}");

        var originalBodyStream = context.Response.Body;
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        try
        {
            await _next(context);
        }
        finally
        {
            context.Response.Body.Seek(0, SeekOrigin.Begin);
            var responseText = await new StreamReader(context.Response.Body).ReadToEndAsync();
            Console.WriteLine($"[Response] {context.Response.StatusCode}: {responseText}");

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            await responseBody.CopyToAsync(originalBodyStream);
            context.Response.Body = originalBodyStream; // Restore the original stream
        }
    }
}
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;

    public ExceptionHandlingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 500;
            context.Response.ContentType = "application/json";
            var errorResponse = new
            {
                error = "An unexpected error occurred.",
                details = ex.Message
            };
            var json = System.Text.Json.JsonSerializer.Serialize(errorResponse);
            await context.Response.WriteAsync(json);
            // Optionally log the exception here
            Console.WriteLine($"[Exception] {ex}");
        }
    }
}public class SimpleTokenValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _validToken;

    public SimpleTokenValidationMiddleware(RequestDelegate next, IConfiguration config)
    {
        _next = next;
        // You can set this in appsettings.json or hardcode for demo
        _validToken = config["ApiToken"] ?? "mysecrettoken";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Only protect API routes (e.g., /blogs)
        if (context.Request.Path.StartsWithSegments("/blogs"))
        {
            var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
            if (authHeader == null || !authHeader.StartsWith("Bearer "))
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsync("{\"error\":\"Missing or invalid Authorization header\"}");
                return;
            }

            var token = authHeader.Substring("Bearer ".Length).Trim();
            if (token != _validToken)
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsync("{\"error\":\"Invalid token\"}");
                return;
            }
        }

        await _next(context);
    }
}