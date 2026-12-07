using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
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
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContext, RequestContext>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IBusinessCalendar, BusinessCalendar>();
builder.Services.AddSingleton<ImmutabilityInterceptor>();
builder.Services.AddDbContext<AppDbContext>((services, options) => options
    .UseSqlite(services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
    .AddInterceptors(services.GetRequiredService<ImmutabilityInterceptor>()));

var app = builder.Build();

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
