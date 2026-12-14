using Microsoft.Extensions.Options;

namespace DahuaMachineDocking.WebApi.Options
{
    /// <summary>
    /// 用一个委托实现的 <see cref="IValidateOptions{TOptions}"/>（避免为每个配置类写一个校验类）。
    /// </summary>
    internal sealed class DelegateValidateOptions<T> : IValidateOptions<T> where T : class
    {
        private readonly Func<T, string?> _validate;

        public DelegateValidateOptions(Func<T, string?> validate) => _validate = validate;

        public ValidateOptionsResult Validate(string? name, T options)
        {
            var error = _validate(options);

            return string.IsNullOrEmpty(error)
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(error);
        }
    }

    /// <summary>
    /// 配置启动校验：只拦"必然错误"（枚举非法、缺连接串、关键数值 ≤ 0），
    /// 合法但少见的取值（如保留天数 0 = 永久）一律放行，避免升级后启动失败。
    ///
    /// <para>
    /// 校验在 Host 启动阶段执行（<c>ValidateOnStart</c>），配置写错会立刻退出并打印明确原因，
    /// 而不是等到运行期某次调用才失败。
    /// </para>
    /// </summary>
    public static class DahuaOptionsValidation
    {
        /// <summary>
        /// 注册并<b>立即</b>执行各配置节的校验。
        ///
        /// <para>
        /// 注意：部分配置（如任务库）由 <c>FromConfiguration</c> 手工构造后以
        /// <c>Options.Create</c> 注册单例，不经过 <c>IOptionsFactory</c>，
        /// 因此 <c>ValidateOnStart</c> 看不到它们 —— 这里在装配阶段直接校验，配置写错立刻抛异常。
        /// </para>
        /// </summary>
        public static IServiceCollection AddDahuaOptionsValidation(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            var errors = new List<string>();

            void Check(string? error)
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    errors.Add(error);
                }
            }

            Check(ValidateTaskQueue(AcsTaskQueueOptions.FromConfiguration(configuration)));
            Check(ValidateEventStore(configuration.GetSection(AcsEventStoreOptions.SectionName).Get<AcsEventStoreOptions>() ?? new()));
            Check(ValidateEventQueue(configuration.GetSection(AcsEventQueueOptions.SectionName).Get<AcsEventQueueOptions>() ?? new()));
            Check(ValidateEventReconcile(configuration.GetSection(AcsEventReconcileOptions.SectionName).Get<AcsEventReconcileOptions>() ?? new()));
            Check(ValidateApiAuth(configuration.GetSection(ApiAuthOptions.SectionName).Get<ApiAuthOptions>() ?? new()));
            Check(ValidateDeviceOps(configuration.GetSection(DeviceOpsOptions.SectionName).Get<DeviceOpsOptions>() ?? new()));
            Check(ValidateLogging(configuration.GetSection(DahuaLoggingOptions.SectionName).Get<DahuaLoggingOptions>() ?? new()));
            Check(ValidateMediaCleanup(configuration.GetSection(MediaCleanupOptions.SectionName).Get<MediaCleanupOptions>() ?? new()));
            Check(ValidateTimeSync(configuration.GetSection(DeviceTimeSyncOptions.SectionName).Get<DeviceTimeSyncOptions>() ?? new()));
            Check(ValidateQueueMode(configuration.GetSection(QueueModeOptions.SectionName).Get<QueueModeOptions>() ?? new()));
            Check(ValidateAlarmForward(configuration.GetSection(AlarmForwardOptions.SectionName).Get<AlarmForwardOptions>() ?? new()));
            Check(ValidateSnapPending(configuration.GetSection(SnapPendingOptions.SectionName).Get<SnapPendingOptions>() ?? new()));

            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    "配置校验失败（请修正 appsettings.json 或环境变量后重启）：\n- " +
                    string.Join("\n- ", errors));
            }

            // 对走 IOptions 的配置再挂一层启动校验（双保险）
            AddValidation<AcsTaskQueueOptions>(services, ValidateTaskQueue);
            AddValidation<AcsEventStoreOptions>(services, ValidateEventStore);
            AddValidation<AcsEventQueueOptions>(services, ValidateEventQueue);
            AddValidation<AcsEventReconcileOptions>(services, ValidateEventReconcile);
            AddValidation<ApiAuthOptions>(services, ValidateApiAuth);
            AddValidation<DeviceOpsOptions>(services, ValidateDeviceOps);
            AddValidation<DahuaLoggingOptions>(services, ValidateLogging);
            AddValidation<MediaCleanupOptions>(services, ValidateMediaCleanup);
            AddValidation<DeviceTimeSyncOptions>(services, ValidateTimeSync);
            AddValidation<QueueModeOptions>(services, ValidateQueueMode);
            AddValidation<AlarmForwardOptions>(services, ValidateAlarmForward);

            return services;
        }

        private static void AddValidation<T>(IServiceCollection services, Func<T, string?> validate) where T : class
        {
            services.AddSingleton<IValidateOptions<T>>(new DelegateValidateOptions<T>(validate));
            services.AddOptions<T>().ValidateOnStart();
        }

        private static string? ValidateTaskQueue(AcsTaskQueueOptions options)
        {
            if (options.ResolveProvider() != AcsTaskStoreProvider.Sqlite &&
                string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                return "Dahua:TaskQueue:ConnectionString 必填（Provider 不是 Sqlite 时）";
            }

            if (options.MaxAttempts <= 0)
            {
                return "Dahua:TaskQueue:MaxAttempts 必须 > 0";
            }

            if (options.MaxRetained <= 0)
            {
                return "Dahua:TaskQueue:MaxRetained 必须 > 0";
            }

            if (options.OfflineRetrySeconds < 0)
            {
                return "Dahua:TaskQueue:OfflineRetrySeconds 不能为负数";
            }

            return null;
        }

        private static string? ValidateEventStore(AcsEventStoreOptions options)
        {
            if (options.ResolveProvider() != EventStoreProvider.Sqlite &&
                string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                return "Dahua:EventStore:ConnectionString 必填（Provider 不是 Sqlite 时）";
            }

            if (options.MaxPayloadBytes <= 0)
            {
                return "Dahua:EventStore:MaxPayloadBytes 必须 > 0";
            }

            if (options.RetentionDays < 0)
            {
                return "Dahua:EventStore:RetentionDays 不能为负数（0 = 永久保留）";
            }

            return null;
        }

        private static string? ValidateEventQueue(AcsEventQueueOptions options)
        {
            if (options.Consumer.BatchSize <= 0)
            {
                return "Dahua:EventQueue:Consumer:BatchSize 必须 > 0";
            }

            if (options.Consumer.MaxAttempts <= 0)
            {
                return "Dahua:EventQueue:Consumer:MaxAttempts 必须 > 0";
            }

            if (options.PublishMaxAttempts <= 0)
            {
                return "Dahua:EventQueue:PublishMaxAttempts 必须 > 0";
            }

            if (options.ResolveProvider() == AcsEventQueueProvider.Msmq &&
                string.IsNullOrWhiteSpace(options.Msmq.QueuePath) &&
                string.IsNullOrWhiteSpace(options.QueueName))
            {
                return "Dahua:EventQueue:QueueName 必填（MSMQ 后端时）";
            }

            if (options.ResolveProvider() == AcsEventQueueProvider.RabbitMq &&
                string.IsNullOrWhiteSpace(options.RabbitMq.HostName))
            {
                return "Dahua:EventQueue:RabbitMq:HostName 必填（RabbitMQ 后端时）";
            }

            return null;
        }

        private static string? ValidateEventReconcile(AcsEventReconcileOptions options)
        {
            if (options.IntervalSeconds <= 0)
            {
                return "Dahua:EventReconcile:IntervalSeconds 必须 > 0";
            }

            if (options.MaxPagesPerRun <= 0)
            {
                return "Dahua:EventReconcile:MaxPagesPerRun 必须 > 0";
            }

            if (options.OverlapSeconds < 0)
            {
                return "Dahua:EventReconcile:OverlapSeconds 不能为负数";
            }

            return null;
        }

        private static string? ValidateApiAuth(ApiAuthOptions options)
        {
            if (options.ResolveProvider() != ApiAuthStoreProvider.Sqlite &&
                string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                return "Dahua:ApiAuth:ConnectionString 必填（Provider 不是 Sqlite 时）";
            }

            if (options.Enabled && string.IsNullOrWhiteSpace(options.TableName))
            {
                return "Dahua:ApiAuth:TableName 不能为空";
            }

            if (options.AccessLogIntervalSeconds < 0)
            {
                return "Dahua:ApiAuth:AccessLogIntervalSeconds 不能为负数";
            }

            if (options.CacheSeconds < 0)
            {
                return "Dahua:ApiAuth:CacheSeconds 不能为负数";
            }

            return null;
        }

        private static string? ValidateDeviceOps(DeviceOpsOptions options)
        {
            if (options.SlowCallThresholdMs <= 0)
            {
                return "Dahua:DeviceOps:SlowCallThresholdMs 必须 > 0";
            }

            if (options.DefaultTimeoutMs <= 0 || options.QueryTimeoutMs <= 0 || options.DownloadTimeoutMs <= 0)
            {
                return "Dahua:DeviceOps 的超时配置必须 > 0（DefaultTimeoutMs / QueryTimeoutMs / DownloadTimeoutMs）";
            }

            if (options.DegradedAfterFailures <= 0)
            {
                return "Dahua:DeviceOps:DegradedAfterFailures 必须 > 0";
            }

            return null;
        }

        private static string? ValidateLogging(DahuaLoggingOptions options)
        {
            if (options.RetentionDays <= 0)
            {
                return "Dahua:Logging:RetentionDays 必须 > 0";
            }

            if (options.CleanupIntervalHours <= 0)
            {
                return "Dahua:Logging:CleanupIntervalHours 必须 > 0";
            }

            return null;
        }

        private static string? ValidateMediaCleanup(MediaCleanupOptions options)
        {
            if (options.Enabled && options.RetentionDays <= 0)
            {
                return "Dahua:MediaCleanup:RetentionDays 必须 > 0（关闭清理请设 Enabled=false）";
            }

            if (options.MaxBytes < 0)
            {
                return "Dahua:MediaCleanup:MaxBytes 不能为负数（0 = 不限）";
            }

            if (options.CleanupIntervalHours <= 0)
            {
                return "Dahua:MediaCleanup:CleanupIntervalHours 必须 > 0";
            }

            return null;
        }

        private static string? ValidateTimeSync(DeviceTimeSyncOptions options)
        {
            if (options.ToleranceSeconds < 0)
            {
                return "Dahua:TimeSync:ToleranceSeconds 不能为负数（0 = 每轮都下发）";
            }

            if (!Enum.TryParse<DeviceClockMode>(options.ClockMode?.Trim(), ignoreCase: true, out _))
            {
                return "Dahua:TimeSync:ClockMode 只能是 Auto / Local / Utc";
            }

            return null;
        }

        private static string? ValidateQueueMode(QueueModeOptions options)
        {
            if (options.ReceiptTimeoutMinutes <= 0)
            {
                return "QueueMode:ReceiptTimeoutMinutes 必须 > 0";
            }

            if (options.ReceiptBatchSize <= 0)
            {
                return "QueueMode:ReceiptBatchSize 必须 > 0";
            }

            if (options.ReceiptRetrySeconds < 0)
            {
                return "QueueMode:ReceiptRetrySeconds 不能为负数";
            }

            if (options.ReceiptMaxAttempts <= 0)
            {
                return "QueueMode:ReceiptMaxAttempts 必须 > 0";
            }

            return null;
        }

        private static string? ValidateAlarmForward(AlarmForwardOptions options)
        {
            // Targets 留空 = 事件只入库、不外发，无需校验
            if (options.Targets is not { Count: > 0 } targets)
            {
                return null;
            }

            foreach (var target in targets)
            {
                if (target is null)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(target.Address))
                {
                    return "AlarmForward:Targets 里的每个目标都必须配置 Address";
                }

                var address = target.Address.Trim();
                var kind = target.Type ??
                           (address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                               ? AlarmForwardTargetKind.Http
                               : AlarmForwardTargetKind.Msmq);

                if (kind == AlarmForwardTargetKind.Http && target.TimeoutSeconds <= 0)
                {
                    return $"AlarmForward:Targets（{target.Name ?? address}）的 TimeoutSeconds 必须 > 0";
                }
            }

            return null;
        }

        private static string? ValidateSnapPending(SnapPendingOptions options)
        {
            if (options.BatchSize <= 0)
            {
                return "Dahua:SnapPending:BatchSize 必须 > 0";
            }

            if (options.PollIntervalMs <= 0)
            {
                return "Dahua:SnapPending:PollIntervalMs 必须 > 0";
            }

            if (options.MaxAttempts <= 0)
            {
                return "Dahua:SnapPending:MaxAttempts 必须 > 0";
            }

            if (options.RetainDays < 0)
            {
                return "Dahua:SnapPending:RetainDays 不能为负数（0 = 不清理）";
            }

            return null;
        }
    }
}
