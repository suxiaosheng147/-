using System;
using NCrontab;

namespace DahuaMachineDocking.Sdk.Method
{

public static class CronTabHelper
{
    /// <summary>
    /// 对外统一入口：获取上一轮已执行时间
    /// </summary>
    public static DateTime? GetLastExecuteTime(string cronExpr)
    {
        try
        {
            var opt = new CrontabSchedule.ParseOptions { IncludingSeconds = false };
            var schedule = CrontabSchedule.Parse(cronExpr, opt);
            DateTime now = DateTime.Now;

            // 从当前时间往前扫描，最大回溯范围31天（覆盖月/周周期）
            DateTime scanStart = now.AddDays(-31);
            DateTime lastMatch = scanStart;
            bool found = false;
            DateTime cursor = scanStart;

            while (true)
            {
                DateTime next = schedule.GetNextOccurrence(cursor);
                if (next > now)
                    break;

                found = true;
                lastMatch = next;
                cursor = next.AddTicks(1);
            }

            return found ? lastMatch : null;
        }
        catch (Exception ex)
        {
            LogHelper.Warn($"Cron解析失败 [{cronExpr}]：{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 获取上上轮执行时间
    /// </summary>
    public static DateTime? GetPrevLastExecuteTime(string cronExpr)
    {
        var last = GetLastExecuteTime(cronExpr);
        if (!last.HasValue) return null;

        try
        {
            var opt = new CrontabSchedule.ParseOptions { IncludingSeconds = false };
            var schedule = CrontabSchedule.Parse(cronExpr, opt);
            DateTime scanStart = last.Value.AddDays(-31);
            DateTime prevMatch = scanStart;
            bool found = false;
            DateTime cursor = scanStart;

            while (true)
            {
                DateTime next = schedule.GetNextOccurrence(cursor);
                if (next >= last.Value)
                    break;

                found = true;
                prevMatch = next;
                cursor = next.AddTicks(1);
            }

            return found ? prevMatch : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 判断是否为 */N 分钟固定间隔表达式
    /// </summary>
    private static bool IsFixedMinuteIntervalCron(string cron, out int interval)
    {
        interval = 0;
        string[] parts = cron.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5)
            return false;

        string minutePart = parts[0];
        if (!minutePart.StartsWith("*/"))
            return false;
        if (parts[1] != "*" || parts[2] != "*" || parts[3] != "*" || parts[4] != "*")
            return false;

        string numStr = minutePart.Substring(2);
        if (!int.TryParse(numStr, out int val) || val <= 0)
            return false;

        interval = val;
        return true;
    }

    /// <summary>
    /// 获取下一次未来执行时间
    /// </summary>
    public static DateTime? GetNextExecuteTime(string cronExpr)
    {
        try
        {
            var opt = new CrontabSchedule.ParseOptions { IncludingSeconds = false };
            var schedule = CrontabSchedule.Parse(cronExpr, opt);
            return schedule.GetNextOccurrence(DateTime.Now);
        }
        catch
        {
            return null;
        }
    }
}}
