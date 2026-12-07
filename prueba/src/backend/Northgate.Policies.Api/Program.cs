using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Features.Policies;
using Northgate.Policies.Api.Features.Quotes;
using Northgate.Policies.Api.Http.Context;
using Northgate.Policies.Api.Http.Errors;
using Northgate.Policies.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers(options =>
    {
        // DTOs use nullable properties; each feature validator reports missing fields with its own code.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        options.Filters.Add(new AgentIdFilter());
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = InvalidModelStateResponse.Create);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
// Business-rule rejections are expected outcomes, not failures. The framework middleware would log every one
// as an error with a stack trace; ProblemDetailsExceptionHandler logs the genuinely unhandled ones instead.
builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContext, RequestContext>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IBusinessCalendar, BusinessCalendar>();
builder.Services.AddSingleton<ImmutabilityInterceptor>();
builder.Services.AddSingleton(services =>
    ReviewRuleOptions.Load(services.GetRequiredService<IConfiguration>(), BusinessTypeSeed.Codes));
builder.Services.AddScoped<QuoteService>();
builder.Services.AddScoped<PolicyService>();
builder.Services.AddScoped<PolicySearch>();
builder.Services.AddDbContext<AppDbContext>((services, options) => options
    .UseSqlite(services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
    .AddInterceptors(services.GetRequiredService<ImmutabilityInterceptor>()));

var app = builder.Build();

// Fail fast on an invalid Review_Rule configuration (R07-RULE-6).
app.Services.GetRequiredService<ReviewRuleOptions>();

using (var scope = app.Services.CreateScope())
{
    DatabaseInitializer.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();

/// <summary>Entry point, public so that integration tests can host the API.</summary>
public partial class Program;
