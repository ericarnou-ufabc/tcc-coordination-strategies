var builder = WebApplication.CreateBuilder(args);

// Composition root. Strategy selection (STRATEGY=E1|E2|E3) is wired here in M3/M4 and nowhere else (EQ1).
var app = builder.Build();

app.MapGet("/health", () => Results.Ok());

await app.RunAsync();

/// <summary>Entry point; public so integration tests can host the API with WebApplicationFactory.</summary>
public partial class Program;
