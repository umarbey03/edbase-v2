using Zinnur.Application.SelfStudy.Nudges;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Application.Jobs;
using Zinnur.Application.LiveSessions.Services;
using Zinnur.Application.Media;
using Zinnur.Application.Payments.Services;
using Zinnur.Application.Progress.Services;
using Zinnur.Application.Penalties.Services;
using Zinnur.Application.Scheduling.Services;
using Zinnur.Application.Settings.Services;
using Zinnur.Application.TeacherAvailability.Services;
using Zinnur.Infrastructure;
using Zinnur.Infrastructure.Services;

namespace Zinnur.WebApi.Workers;

/// <summary>
/// Fon vazifalari modulini DI'ga ulaydi (FAZA 5.5).
///
/// ★ NIMA UCHUN <c>Program.cs</c> DA EMAS: kompozitsiya ildizi allaqachon
/// uzun va bu modul beshta ro'yxatdan o'tkazishni talab qiladi. Bitta
/// kengaytma metodi (<c>AddZinnurNotifications</c> bilan bir xil uslub)
/// <c>Program.cs</c> ga bitta qator qo'shadi.
/// </summary>
internal static class JobsSetup
{
    public static IServiceCollection AddZinnurJobs(
        this IServiceCollection services, IConfiguration configuration)
    {
        var options = JobsOptions.Read(configuration);

        services.AddSingleton(options);

        // ---------------------------------------------------------------- qulf
        //
        // SINGLETON va o'z ulanishini O'ZI ochadi — EF ning ulanish hovuzi
        // BILAN ISHLAMAYDI (sabab: `PostgresAdvisoryJobLock` izohi).
        //
        // Ro'yxat Infrastructure'ning `AddInfrastructure` ida emas, shu
        // yerda: modul o'z bog'liqliklarini o'zi ulaydi (notifikatsiya
        // moduli `RedisMessageRateLimiter` ni aynan shunday ulaydi).
        var connectionString = configuration
            .GetConnectionString(DependencyInjection.PostgresConnectionName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"'ConnectionStrings:{DependencyInjection.PostgresConnectionName}' sozlanmagan — "
                + "fon vazifalari qulfi baza ulanishisiz ishlay olmaydi.");
        }

        services.AddSingleton<IJobLock>(sp => new PostgresAdvisoryJobLock(
            connectionString,
            sp.GetRequiredService<ILogger<PostgresAdvisoryJobLock>>()));

        // Yurgizuvchi HOLATSIZ va faqat singleton'larga tayanadi
        // (`IJobLock`, `TimeProvider`, `ILogger`) — shuning uchun o'zi ham
        // SINGLETON. Scoped bo'lsa hech narsa yutilmasdi, lekin "captive
        // dependency" savolini har safar qaytadan tekshirish kerak bo'lardi.
        services.AddSingleton<IJobRunner, JobRunner>();

        // ---------------------------------------------------------------- vazifalar
        //
        // SCOPED — ikkalasi ham `DbContext` ga (port orqali) tayanadi.
        // Rejalashtiruvchi HAR aylanishda yangi scope ochadi: aks holda
        // bitta `DbContext` ulanishni ilova umri davomida ushlab turardi va
        // o'zgarish kuzatuvchisi cheksiz o'sardi.
        //
        // Sozlamalar konstruktorga QIYMAT sifatida uzatiladi: Application
        // qatlami konfiguratsiya tizimini bilmaydi (izoh:
        // `SessionAutoCloseSettings`).
        if (options.SessionAutoCloseEnabled)
        {
            services.AddScoped<IScheduledJob>(sp => new SessionAutoCloseJob(
                sp.GetRequiredService<IApplicationDbContext>(),
                sp.GetRequiredService<ILiveSessionService>(),
                sp.GetRequiredService<IPresenceService>(),
                sp.GetRequiredService<TimeProvider>(),
                options.SessionAutoClose,
                sp.GetRequiredService<ILogger<SessionAutoCloseJob>>()));
        }

        if (options.MonthlyBillingEnabled)
        {
            services.AddScoped<IScheduledJob>(sp => new MonthlyBillingJob(
                sp.GetRequiredService<IApplicationDbContext>(),
                sp.GetRequiredService<IPaymentService>(),
                options.MonthlyBilling,
                sp.GetRequiredService<ILogger<MonthlyBillingJob>>()));
        }

        if (options.TeacherMorningCheckinEnabled)
        {
            services.AddScoped<IScheduledJob>(sp => new TeacherMorningCheckinJob(
                sp.GetRequiredService<ITeacherAvailabilityService>(),
                sp.GetRequiredService<IScheduleTimeZoneProvider>(),
                sp.GetRequiredService<TimeProvider>(),
                options.TeacherMorningCheckin));
        }

        // ★ JARIMA SKANERI (2026-08-18) — SHARTSIZ ro'yxatdan o'tadi,
        //   `ChatRetentionJob` bilan AYNI sabab: yoqish/o'chirish qarori
        //   MUHIT bayrog'ida emas, PANELDAGI tarif sozlamasida
        //   (`penalty.missed_lesson` = 0 bo'lsa servis darhol chiqadi).
        //   Muhit bayrog'i qo'yilsa, panelda tarif turgan bo'lsa-yu
        //   jarima hech qachon yozilmasligi mumkin edi — jimgina yolg'on.
        services.AddScoped<IScheduledJob>(sp => new PenaltyScanJob(
            sp.GetRequiredService<IPenaltyService>(),
            options.PenaltyScan));

        // ★ BALL DAFTARI (2026-10-23) — SHARTSIZ, jarima skaneri bilan AYNI
        //   sabab: yoqish qarori paneldagi `gamification.points_enabled`.
        services.AddScoped<IScheduledJob>(sp => new PointsSyncJob(
            sp.GetRequiredService<IPointsSyncService>(),
            options.PointsSync));

        // ★ MUSTAQIL KURATORLARI (2026-11-20) — SHARTSIZ: ro'yxat bo'sh
        //   bo'lsa vazifa darhol chiqadi. Har daqiqada: yangi o'quvchi ko'pi
        //   bilan bir daqiqa kuratorsiz turadi.
        // ★ KUNLIK SERIYA ESLATMASI (2026-11-21) — SHARTSIZ: yoqish qarori
        //   paneldagi `gamification.streak_reminder_enabled`, vaqt oynasi servisda.
        services.AddScoped<IScheduledJob>(sp => new Zinnur.Application.Progress.Services.StreakReminderJob(
            sp.GetRequiredService<Zinnur.Application.Progress.Services.IStreakReminderService>()));

        // ★ DARS ESLATMALARI (2026-12-26) — SHARTSIZ: yoqish qarori paneldagi
        //   `lessons.reminders_enabled`, vaqt oynalari servisda.
        services.AddScoped<IScheduledJob>(sp => new LessonReminderJob(
            sp.GetRequiredService<ILessonReminderService>()));

        services.AddScoped<IScheduledJob>(sp => new SelfStudyAutoAssignJob(
            sp.GetRequiredService<Zinnur.Application.SelfStudy.Pool.ICuratorPoolService>(),
            TimeSpan.FromMinutes(1)));

        // ★ MUSTAQIL ESLATMALAR (2026-11-25) — SHARTSIZ, ball daftari bilan
        //   AYNI sabab: yoqish qarori paneldagi `selfstudy.nudges_enabled`.
        services.AddScoped<IScheduledJob>(sp => new SelfStudyNudgeJob(
            sp.GetRequiredService<ISelfStudyNudgeService>(),
            options.SelfStudyNudge));

        // ================================================================
        // 🔴 CHAT TARIXINI TOZALASH — SHARTSIZ RO'YXATDAN O'TADI.
        //
        // Yuqoridagi ikki vazifa MUHIT bayrog'i ostida turibdi, bu esa
        // ATAYLAB turmaydi. Sabab: uni yoqish/o'chirish administratorning
        // paneldagi qarori (`chat.retention_enabled`) va vazifa uni HAR
        // YURISHDA, `RunAsync` ICHIDA o'qiydi. Agar bu yerda ham `if`
        // bo'lsa, ikki xil "o'chiq" holat paydo bo'lardi va panelda
        // "yoqilgan" ko'rinib turgan sozlama HECH QACHON ishlamasligi
        // mumkin edi — muhit bayrog'i vazifani DI'ga umuman qo'shmagani
        // uchun. Bu eng yomon turdagi xato: jimgina yolg'on.
        //
        // Ro'yxatda turgan, lekin sozlamada o'chiq vazifa ARZON: u har
        // yurishda bitta sozlama so'rovi qiladi va darhol chiqadi.
        // ================================================================
        // ⚠️ `IMediaStorage` — R16b BIRIKTIRMALARI uchun: vazifa xabar
        //    qatorlarini o'chirishdan OLDIN ularning ombordagi obyektlarini
        //    o'chiradi, aks holda R2'da pul turadigan YETIM obyektlar
        //    to'planib borardi (sabab `ChatRetentionJob` izohida).
        services.AddScoped<IScheduledJob>(sp => new ChatRetentionJob(
            sp.GetRequiredService<IApplicationDbContext>(),
            sp.GetRequiredService<ISettingsResolver>(),
            sp.GetRequiredService<IMediaStorage>(),
            sp.GetRequiredService<TimeProvider>(),
            options.ChatRetention,
            sp.GetRequiredService<ILogger<ChatRetentionJob>>()));

        // Rejalashtiruvchini O'CHIRIB QO'YISH mumkin (`Jobs:Enabled=false`):
        // vazifalar DI'da qolaveradi va testlar ularni O'ZI chaqiradi —
        // fon xizmatining uyqusini kutmasdan, natijani darhol tekshiradi.
        if (options.Enabled)
            services.AddHostedService<JobSchedulerWorker>();

        return services;
    }
}
