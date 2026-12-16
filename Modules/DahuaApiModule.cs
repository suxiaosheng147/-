using DahuaMachineDocking.WebApi.Dtos;
using DahuaMachineDocking.WebApi.Endpoints;
using DahuaMachineDocking.WebApi.Middleware;
using DahuaMachineDocking.WebApi.Options;
using DahuaMachineDocking.WebApi.Services.ConfigSeed;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DahuaMachineDocking.WebApi.Modules
{
    /// <summary>
    /// Web API 宿主模块：CORS、MVC/JSON、Swagger、统一异常中间件、静态文件与根路径。
    ///
    /// <para>
    /// 契约（E 批次）：统一返回 <see cref="ApiResponse{T}"/>，路由为 <c>/api/*</c>；
    /// 请求体字段与设备侧参数保持不变。
    /// </para>
    /// </summary>
    public static class DahuaApiModule
    {
        /// <summary>注册 Web 宿主所需的服务（CORS / MVC / JSON / Swagger）。</summary>
        public static IServiceCollection AddDahuaApi(this IServiceCollection services, IConfiguration configuration)
        {
            AddCors(services, configuration);

            services
                .AddControllers()
                .AddJsonOptions(options =>
                {
                    // 与 ASP.NET Core 默认（Web 策略）一致，显式写出来避免后续误改
                    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                    options.JsonSerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
                    // 枚举统一 camelCase（personIssue / succeeded），对接方按小驼峰比对
                    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
                });

            // 最小 API（/ 与 /health）不走 AddControllers 的 JSON 配置，这里单独配一份保持一致
            services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
                options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            });

            AddSwagger(services);

            // 配置种子数据：把控制器清单导出成 RemoteServiceConfig / ApiUrlConfig 的 SQL 脚本
            services.AddScoped<ConfigSeedSqlGenerator>();

            // 统一模型校验失败：返回 ApiResponse + HTTP 400（与业务异常一致）
            services.Configure<ApiBehaviorOptions>(options =>
            {
                options.InvalidModelStateResponseFactory = context =>
                {
                    var message = string.Join("；", context.ModelState
                        .Where(kv => kv.Value?.Errors.Count > 0)
                        .Select(kv => kv.Value!.Errors.First().ErrorMessage));

                    return new BadRequestObjectResult(
                        ApiResponse<object?>.Fail(
                            StatusCodes.Status400BadRequest,
                            string.IsNullOrWhiteSpace(message) ? "参数校验失败" : message));
                };
            });

            return services;
        }

        /// <summary>装配请求管道（异常兜底 → CORS → 静态文件 → Swagger → 控制器与根路径）。</summary>
        public static WebApplication UseDahuaApi(this WebApplication app)
        {
            // 先建立 traceId，保证异常日志也带链路标识
            app.UseMiddleware<RequestTraceMiddleware>();
            app.UseMiddleware<ApiExceptionMiddleware>();

            var corsOptions = app.Services.GetRequiredService<IOptions<DahuaCorsOptions>>().Value;
            if (corsOptions.Enabled)
            {
                app.UseCors(DahuaCorsOptions.PolicyName);
                LogHelper.Info($"CORS 已启用：{(corsOptions.AllowsAnyOrigin ? "*" : string.Join(", ", corsOptions.AllowedOrigins))}");
            }

            // 内置静态页面（后续 wwwroot/events.html）；目录不存在时中间件自动跳过
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = context =>
                {
                    // .html 默认不带 charset，部分代理/浏览器会按本地编码解码导致中文乱码
                    if (string.Equals(Path.GetExtension(context.File.Name), ".html", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Context.Response.ContentType = "text/html; charset=utf-8";
                    }
                },
            });

            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "大华设备对接服务 API v1");
                c.RoutePrefix = "swagger";
            });

            return app;
        }

        /// <summary>映射控制器与根路径（必须放在鉴权中间件之后调用）。</summary>
        public static WebApplication MapDahuaApi(this WebApplication app)
        {
            app.MapControllers();

            // 健康检查（/health/live、/health/ready、/health）与指标（/metrics）
            app.MapDahuaHealthEndpoints();
            app.MapDahuaMetricsEndpoints();

            app.MapGet("/", () => Results.Ok(new
            {
                Service = "DahuaMachineDocking.WebApi",
                Status = "Running",
                Time = DateTime.Now
            }));

            return app;
        }

        private static void AddCors(IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<DahuaCorsOptions>(configuration.GetSection(DahuaCorsOptions.SectionName));

            var corsOptions = configuration.GetSection(DahuaCorsOptions.SectionName).Get<DahuaCorsOptions>()
                              ?? new DahuaCorsOptions();

            if (!corsOptions.Enabled)
            {
                return;
            }

            var allowCredentials = corsOptions.ResolveAllowCredentials(out var corsWarning);
            if (corsWarning is not null)
            {
                LogHelper.Info($"[CORS] {corsWarning}");
            }

            services.AddCors(options =>
            {
                options.AddPolicy(DahuaCorsOptions.PolicyName, policy =>
                {
                    if (corsOptions.AllowsAnyOrigin)
                    {
                        policy.AllowAnyOrigin();
                    }
                    else
                    {
                        policy.WithOrigins(corsOptions.AllowedOrigins.ToArray());
                    }

                    if (corsOptions.AllowsAnyMethod)
                    {
                        policy.AllowAnyMethod();
                    }
                    else
                    {
                        policy.WithMethods(corsOptions.AllowedMethods.ToArray());
                    }

                    if (corsOptions.AllowsAnyHeader)
                    {
                        policy.AllowAnyHeader();
                    }
                    else
                    {
                        policy.WithHeaders(corsOptions.AllowedHeaders.ToArray());
                    }

                    if (corsOptions.ExposedHeaders.Count > 0)
                    {
                        policy.WithExposedHeaders(corsOptions.ExposedHeaders.ToArray());
                    }

                    if (allowCredentials)
                    {
                        policy.AllowCredentials();
                    }

                    if (corsOptions.MaxAgeSeconds > 0)
                    {
                        policy.SetPreflightMaxAge(TimeSpan.FromSeconds(corsOptions.MaxAgeSeconds));
                    }
                });
            });
        }

        private static void AddSwagger(IServiceCollection services)
        {
            services.AddEndpointsApiExplorer();

            services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo
                {
                    Title = "大华设备对接服务 API",
                    Version = "v1",
                    Description = "设备主动注册接入 → 人员/卡/人脸/门禁下发（消息任务模式，返回 TaskId）→ 实时事件监听上传 → 定时考勤记录回补。" +
                                  "所有下发类接口均必须携带设备标识 DeviceSn。"
                });

                var xmlPath = Path.Combine(AppContext.BaseDirectory, "DahuaMachineDocking.WebApi.xml");
                if (File.Exists(xmlPath))
                {
                    options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
                }

                // 接口鉴权（Dahua:ApiAuth）：先在 Swagger 里点 Authorize 贴上 AccessToken，
                // 之后所有 /api 请求都会自动带 Authorization: Bearer <token>。
                options.AddSecurityDefinition("AccessToken", new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "AccessToken",
                    In = ParameterLocation.Header,
                    Name = "Authorization",
                    Description = "先调用 POST /api/auth/token，用 client_id + client_secret 换取 accessToken，" +
                                  "再点 Authorize 填入（也可直接用请求头 Authorization: Bearer <accessToken>）。",
                });

                options.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "AccessToken" },
                    }] = Array.Empty<string>(),
                });
            });
        }
    }
}
