using CleanTemplate.DataAccess;
using CleanTemplate.Middleware;

var builder = WebApplication.CreateBuilder(args);

// --- 1. Register services (what the app CAN do) ---

builder.Services.AddControllers();

// Registers the Refit client, its Polly pipeline and our weather service.
// The detail is in CleanTemplate.Infrastructure/DependencyInjection.cs.
builder.Services.AddDataAccess();

// Consistent JSON errors, plus the mapping from upstream failures to 502/503/504.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ExternalServiceExceptionHandler>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// --- 2. Build the request pipeline (what happens to each request, in order) ---

// First, so that it catches exceptions from everything after it.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // Serves the API description at /openapi/v1.json
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
