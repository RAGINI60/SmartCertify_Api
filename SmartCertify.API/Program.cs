using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SmartCertify.API;
using SmartCertify.API.BackgroundServices;
using SmartCertify.Application;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.DTOValidations;
using SmartCertify.Application.Interfaces;
using SmartCertify.Application.Services;
using SmartCertify.Infrastructure;
using SmartCertify.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddDbContext<SmartCertifyContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DbContext"),
        providerOptions=>providerOptions.EnableRetryOnFailure());
        
});
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidationFilter>();
});


// Every error goes out as ProblemDetails JSON: { status, title, detail }
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddResponseCaching();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
// builder.Services.AddSwaggerGen();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste your JWT token here (without 'Bearer ')"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddAutoMapper(cfg => cfg.AddProfile<ProfileMapping>());

// Fail at startup rather than on every login if the signing key isn't configured (it lives in user-secrets locally).
if (string.IsNullOrWhiteSpace(builder.Configuration["AppSettings:Token"]))
{
    throw new InvalidOperationException(
        "AppSettings:Token is not configured. Set it with: dotnet user-secrets set \"AppSettings:Token\" \"<key>\" --project SmartCertify.API");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {    ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Appsettings:Issuer"],
             ValidateAudience = true,
            ValidAudience = builder.Configuration["Appsettings:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(builder.Configuration["Appsettings:Token"]!))
        };
    });

// Allowed frontend addresses come from config ("Cors:AllowedOrigins"), so production can add its own domain
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() is { Length: > 0 } origins
    ? origins
    : ["http://localhost:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .WithExposedHeaders("Content-Disposition"));   // lets Angular read the download's file name
});
// Limits login/register/password-reset to 5 attempts per minute per IP to slow down password guessing and email spam.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1)
            }));

    // Token renewals: a few per minute is plenty (one per 15 minutes per tab is normal)
    options.AddPolicy("refresh", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));

    // PDF upload / retry start paid AI work: limit per logged-in user
    options.AddPolicy("ai", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
});

builder.Services.AddScoped<ICourseRepository, CourseRepository>();
builder.Services.AddScoped<ICourseService,CouseService>();
builder.Services.AddScoped<IQuestionRepository, QuestionRepository>();
builder.Services.AddScoped<IQuestionService, QuestionService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IValidator<CreateCourseDto>, CreateCourseValidator>();
builder.Services.AddScoped<IValidator<UpdateCourseDto>, UpdateCourseValidator>();
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddValidatorsFromAssemblyContaining<CreateCourseValidator>();  
builder.Services.AddValidatorsFromAssemblyContaining<UpdateCourseValidator>();

// Exams: settings from the "Exams" section of appsettings.json
builder.Services.Configure<ExamOptions>(builder.Configuration.GetSection(ExamOptions.SectionName));
builder.Services.AddScoped<IExamRepository, ExamRepository>();
builder.Services.AddScoped<IExamService, ExamService>();

// Services for Study Materials

// Bind the "StudyMaterials" and "Ollama" sections of appsettings.json to their option classes
builder.Services.Configure<StudyMaterialsOptions>(builder.Configuration.GetSection(StudyMaterialsOptions.SectionName));
builder.Services.Configure<OllamaOptions>(builder.Configuration.GetSection(OllamaOptions.SectionName));

// Typed HttpClient: OllamaClient receives an HttpClient pointed at Ollama, with a long timeout
builder.Services.AddHttpClient<OllamaClient>((sp, client) =>
{
    var ollama = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value;
    client.BaseAddress = new Uri(ollama.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromMinutes(ollama.RequestTimeoutMinutes);
});

builder.Services.AddSingleton<IPdfTextExtractor, PdfPigTextExtractor>();

// Roadmap → PDF download. QuestPDF is free under its Community license (companies < $1M yearly revenue).
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddSingleton<IRoadmapPdfExporter, QuestPdfRoadmapExporter>();
builder.Services.AddSingleton<IStudyProcessingQueue, StudyProcessingQueue>();   // ONE queue for the whole app
builder.Services.AddScoped<IStudyDocumentRepository, StudyDocumentRepository>();
builder.Services.AddScoped<IStudyMaterialService, StudyMaterialService>();

// Gemini (cloud): the API key comes from user-secrets locally / the "Gemini__ApiKey" environment variable when deployed
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.SectionName));
builder.Services.AddHttpClient<GeminiClient>((sp, client) =>
{
    var gemini = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeminiOptions>>().Value;
    client.BaseAddress = new Uri(gemini.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromMinutes(gemini.RequestTimeoutMinutes);
    client.DefaultRequestHeaders.Add("x-goog-api-key", gemini.ApiKey);
});

// "AiProvider" in appsettings picks which AI does the work: "Ollama" (local) or "Gemini" (cloud)
var aiProvider = builder.Configuration["AiProvider"] ?? "Ollama";
if (aiProvider.Equals("Gemini", StringComparison.OrdinalIgnoreCase))
{
    if (string.IsNullOrWhiteSpace(builder.Configuration["Gemini:ApiKey"]))
        throw new InvalidOperationException(
            "AiProvider is Gemini but Gemini:ApiKey is not set. Set it with: dotnet user-secrets set \"Gemini:ApiKey\" \"<key>\" --project SmartCertify.API");

    builder.Services.AddTransient<IEmbeddingService>(sp => sp.GetRequiredService<GeminiClient>());
    builder.Services.AddTransient<IAiHealthService>(sp => sp.GetRequiredService<GeminiClient>());
    builder.Services.AddTransient<IChatLlmService>(sp => sp.GetRequiredService<GeminiClient>());
}
else
{
    builder.Services.AddTransient<IEmbeddingService>(sp => sp.GetRequiredService<OllamaClient>());
    builder.Services.AddTransient<IAiHealthService>(sp => sp.GetRequiredService<OllamaClient>());
    builder.Services.AddTransient<IChatLlmService>(sp => sp.GetRequiredService<OllamaClient>());
}
builder.Services.AddScoped<IStudyRoadmapGenerator, StudyRoadmapGenerator>();   // the AI pipeline (used by the worker)
builder.Services.AddHostedService<StudyProcessingWorker>();                     // takes uploaded PDFs off the queue and runs the pipeline


var app = builder.Build();

// for producntion-level if any update require for the db/sql
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<SmartCertifyContext>();

    db.Database.Migrate();
}

// Configure the HTTP request pipeline.
app.UseExceptionHandler();     // uses GlobalExceptionHandler → ProblemDetails
app.UseStatusCodePages();      // empty 404/405 etc. also get a ProblemDetails body

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // Only outside Development: locally Angular calls http://localhost:5261, and redirecting
    // those calls to https would break the browser's CORS preflight requests.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors("AllowAngular");
app.UseStaticFiles();          // serves wwwroot, e.g. /uploads/profile-pictures/<userId>.jpg
app.UseResponseCaching();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
