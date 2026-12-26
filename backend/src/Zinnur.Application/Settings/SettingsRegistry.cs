using System.Collections.ObjectModel;
using System.Globalization;
using Zinnur.Domain.Enums;

namespace Zinnur.Application.Settings;

/// <summary>
/// ========================================================================
/// SOZLAMALAR REGISTRI — platformadagi BARCHA sozlamalarning yagona ro'yxati
/// ========================================================================
///
/// ★ NIMA UCHUN KODDA: registr bazada bo'lganda yangi kalit SQL bilan
/// qo'shilardi va hech qanday ko'rikdan o'tmasdi. Kodda bo'lgani uchun:
/// noma'lum kalit umuman mavjud emas (404), har kalitning turi va chegarasi
/// bor, va "bu kalitni kim o'qiydi?" degan savolga javob qidiruv bilan
/// topiladi.
///
/// ★ ENV vs BAZA — ASOSIY QOIDA:
///   1) baza qatori bor      -> O'SHA (panelda o'zgartirilgan)
///   2) yo'q, env/appsettings-> O'SHA (deploy bilan kelgan boshlang'ich qiymat)
///   3) u ham yo'q           -> registrdagi standart
/// Ya'ni ENV — BOSHLANG'ICH, BAZA — USTUN.
///
/// ★ ISTISNO — <see cref="SettingSource.Environment"/> kalitlari:
/// ular uchun baza UMUMAN O'QILMAYDI. Bu ro'yxatga tushish mezoni bitta:
/// "kalit bazadan boshqarilsa tizim o'zini o'zi qulflab qo'yadimi yoki
/// xavfsizlik buziladimi?". Har biri uchun sabab
/// <c>ReadOnlyReason</c> da yozilgan va panelda AYNAN shu matn ko'rinadi.
///
/// ★ SIRLAR BAZADA OCHIQ SAQLANADI (shifrlanmaydi). Bu ONGLI QAROR, sabab
/// <see cref="Zinnur.Application.Settings.ISettingsStore"/> izohida batafsil.
/// Qisqasi: shifrlash kalitni talab qiladi, kalit esa muhitda bo'lardi —
/// ya'ni bazani VA muhitni ko'ra olgan hujumchiga foydasi yo'q, lekin
/// kalitni yo'qotish butun integratsiyani qaytarib bo'lmaydigan qiladi.
/// Aynan shuning uchun ro'yxatga tanlov QAT'IY: bazaga faqat AYLANTIRIB
/// (rotate) qutulsa bo'ladigan sirlar tushadi. Tizimni QULFLAY yoki huquqni
/// KENGAYTIRA oladigan sirlar (JWT kaliti, baza ulanish satri) bazaga
/// UMUMAN tushmaydi: bazani o'qiy olgan odam token qalbakilashtira
/// olmasligi kerak.
///
/// ★ <see cref="SettingSource.Database"/> KALITLARI ISH JARAYONIDA
/// O'QILADI. Ular <c>IOptions&lt;T&gt;</c> ga QOTIB QOLMAYDI:
/// <c>IRuntimeSettings</c> keshi orqali har chaqiruvda yangi qiymat
/// olinadi (kesh: shu instansiyada darhol, boshqalarida eng ko'pi 10 s).
/// Ya'ni panel "saqlandi" desa — tizim HAQIQATAN yangi qiymat bilan
/// ishlaydi.
/// </summary>
public static class SettingsRegistry
{
    /// <summary>Barcha sozlamalar — e'lon tartibida (panel shu tartibda chizadi).</summary>
    public static IReadOnlyList<SettingDefinition> All { get; } = Build();

    private static readonly ReadOnlyDictionary<string, SettingDefinition> Index =
        new(All.ToDictionary(d => d.Key, StringComparer.Ordinal));

    /// <summary>Kalit bo'yicha topadi. Noma'lum kalit — <c>false</c> (404 ga aylanadi).</summary>
    public static bool TryGet(string? key, out SettingDefinition definition)
    {
        definition = null!;

        if (string.IsNullOrWhiteSpace(key))
            return false;

        return Index.TryGetValue(key, out definition!);
    }

    /// <summary>Guruh nomi (o'zbekcha) — panel bo'lim sarlavhasi sifatida ishlatadi.</summary>
    public static string GroupName(SettingGroup group) => group switch
    {
        SettingGroup.General => "Umumiy",
        SettingGroup.Finance => "Moliya",
        SettingGroup.Telegram => "Telegram",
        SettingGroup.LiveKit => "LiveKit (jonli dars)",
        SettingGroup.Storage => "Ombor (fayllar)",
        SettingGroup.Security => "Xavfsizlik",
        SettingGroup.Content => "O'quv kontenti",
        SettingGroup.Chat => "Guruh chati",
        SettingGroup.Gamification => "Ball tizimi",
        SettingGroup.Sales => "Onlayn sotuv",
        _ => group.ToString(),
    };

    /// <summary>Guruh izohi — bo'lim ostidagi bir qatorli tushuntirish.</summary>
    public static string GroupDescription(SettingGroup group) => group switch
    {
        SettingGroup.General => "Platformaning umumiy xatti-harakati.",
        SettingGroup.Finance => "Qarz uchun bloklash chegarasi va qamrovi.",
        SettingGroup.Telegram => "Telegram bot orqali xabar yuborish.",
        SettingGroup.LiveKit => "Jonli dars serveri bilan bog'lanish parametrlari.",
        SettingGroup.Storage => "Uy vazifasi fayllari saqlanadigan obyekt ombori.",
        SettingGroup.Security => "Sessiya, token va ulanish sirlari.",
        SettingGroup.Content => "Dars videosi va rasmlari uchun hajm chegaralari.",
        SettingGroup.Chat =>
            "Guruh chati tarixini avtomatik tozalash. 🔴 O'chirish QAYTARILMAYDI.",
        SettingGroup.Gamification => "O'quvchilar balli, reytingi va darsdan keyingi xabarlar.",
        SettingGroup.Sales =>
            "Saytda o'zi ro'yxatdan o'tish, tarif sotib olish va to'lovni xodim tasdiqlashi.",
        _ => string.Empty,
    };

    /// <summary>
    /// ⚠️ Bu matn BIR NECHTA kalitda takrorlanadi, chunki sabab ham AYNI:
    /// qiymat ilova ISHGA TUSHGANDA bir marta o'qiladi va singleton xizmatga
    /// qotib qoladi. Bazadan o'zgartirilsa panel "saqlandi" derdi-yu, tizim
    /// eski qiymat bilan ishlayverardi — bu eng yomon turdagi xato:
    /// jimgina yolg'on.
    /// </summary>
    private const string StartupBoundReason =
        "Bu qiymat ilova ishga tushganda bir marta o'qiladi va xizmatlarga qotib qoladi. "
        + "Paneldan o'zgartirilsa tizim baribir eski qiymat bilan ishlayverardi. "
        + "O'zgartirish uchun muhit o'zgaruvchisini tahrirlab, API'ni qayta ishga tushiring.";

    private static SettingDefinition[] Build() =>
    [
        // ================================================================ UMUMIY

        new()
        {
            Key = "general.time_zone",
            Group = SettingGroup.General,
            DisplayName = "Vaqt zonasi",
            Description =
                "Dars jadvali AYNAN shu zonaning devor-vaqtida tuziladi. "
                + "Guruhning 19:00 boshlanish vaqti shu zona bo'yicha UTC'ga o'giriladi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.TimeZone,
            Source = SettingSource.Environment,
            ConfigurationKey = "App:TimeZone",
            DefaultValue = "Asia/Tashkent",
            ReadOnlyReason =
                "Zona o'zgarsa ALLAQACHON yaratilgan darslar eski zonada, yangilari esa "
                + "yangisida hisoblanardi — jadval ikkiga bo'linib ketardi. Bundan tashqari "
                + "zona ishga tushishda bir marta o'qiladi. " + StartupBoundReason,
        },

        new()
        {
            Key = "general.support_contact",
            Group = SettingGroup.General,
            DisplayName = "Muammo/fikr-taklif kontakti",
            Description =
                "O'quvchiga ko'rsatiladigan bog'lanish manzili (masalan Telegram "
                + "`@username` yoki telefon raqami) — \"Mening guruhim\" oynasida "
                + "muammo yoki fikr-taklif uchun chiqadi. Bo'sh bo'lsa oynada bu "
                + "qator umuman ko'rsatilmaydi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "General:SupportContact",
            MaxLength = 200,
        },

        /* ═══════════════════════════════════════════════════════════════
         * JARIMA TARIFLARI BU YERDA EMAS (2026-08-18 da ko'chirildi).
         *
         * Ilgari `penalty.late_per_minute` va `penalty.missed_lesson`
         * shu registrda turardi. Endi ular — `PenaltyCategories`
         * jadvalidagi TIZIM TARIFLARI va "Jarimalar → Tariflar"
         * bo'limidan boshqariladi.
         *
         * ★ SABAB: loyiha egasi jarima turlarini O'ZI qo'sha olishini
         *   so'radi. Kalit/qiymat sozlamasi bunga yaramaydi — har
         *   tarifda to'rtta bog'liq maydon bor va ular RO'YXAT bo'lib
         *   o'sadi (batafsil `PenaltyCategory` izohida).
         * ═══════════════════════════════════════════════════════════ */

        // ================================================================ MOLIYA

        new()
        {
            Key = "finance.block_threshold",
            StorageKey = FinanceKeys.Threshold,
            Group = SettingGroup.Finance,
            DisplayName = "Bloklash chegarasi (so'm)",
            Description =
                "Qarz SHU SUMMADAN OSHGANDA o'quvchi bloklanadi (teng bo'lsa bloklanmaydi). "
                + "Tariflar ko'tarilganda o'quv bo'limi shu raqamni o'zgartiradi — "
                + "shuning uchun u bazada va o'zgarish darhol kuchga kiradi.",
            Kind = SettingValueKind.Money,
            Source = SettingSource.Database,
            ConfigurationKey = "Payments:DefaultBlockThreshold",
            DefaultValue = "540000",
            Minimum = 0m,

            // Yuqori chegara ATAYLAB bor: nol qo'shib yuborish (5 400 000)
            // hech kimni bloklamaydigan holatga olib kelardi va buni hech kim
            // sezmasdi. 100 mln — aniq xato belgisi.
            Maximum = 100_000_000m,
        },

        new()
        {
            Key = "finance.block_scope",
            StorageKey = FinanceKeys.Scope,
            Group = SettingGroup.Finance,
            DisplayName = "Bloklash qamrovi",
            Description =
                "Qarzdor nimadan mahrum bo'ladi: None — hech nimadan, Video — video darslardan, "
                + "Live — jonli darsdan, Platform — butun platformadan.",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,
            ConfigurationKey = "Payments:DefaultBlockScope",
            DefaultValue = nameof(PaymentBlockScope.Video),
            Choices = Enum.GetNames<PaymentBlockScope>(),
        },

        new()
        {
            Key = "finance.enforce_block",
            Group = SettingGroup.Finance,
            DisplayName = "Qattiq rejim",
            Description =
                "Yoqilgan bo'lsa qarzdor haqiqatan bloklanadi. O'chirilgan bo'lsa qarz "
                + "hisoblanadi va ko'rinadi, lekin hech kim bloklanmaydi (yumshoq rejim).",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Environment,
            ConfigurationKey = "Payments:EnforceBlock",
            DefaultValue = "true",
            ReadOnlyReason =
                "Bu MUHIT xossasi, biznes qarori emas. Staging bazasi odatda prod nusxasidan "
                + "tiklanadi — kalit bazada tursa prod'ning \"qattiq rejim\" qiymati staging'ga "
                + "ham ko'chib o'tardi va sinov foydalanuvchilari bloklanib qolardi. "
                + "Muhit o'zgaruvchisi esa nusxa bilan ko'chmaydi.",
        },

        // ================================================================ TELEGRAM

        new()
        {
            Key = "telegram.bot_token",
            Group = SettingGroup.Telegram,
            DisplayName = "Bot tokeni",
            Description =
                "@BotFather bergan token. Xabar yuborish va Mini App imzosini tekshirish "
                + "uchun kerak. Bo'sh bo'lsa Telegram funksiyalari butunlay o'chiq bo'ladi. "
                + "★ Token o'g'irlanganda uni SHU YERDAN almashtirish kifoya — serverga "
                + "kirish yoki qayta joylashtirish shart emas. "
                + "🔴 2026-08-13 dan bu qiymat TIZIMGA KIRISHNI ham belgilaydi: "
                + "email va parol olib tashlangan, kirishning ikkala yo'li ham "
                + "(Mini App imzosi va telefonga yuboriladigan kod) shu tokenga tayanadi.",
            Kind = SettingValueKind.Secret,
            Format = SettingFormat.TelegramToken,
            Source = SettingSource.Database,
            ConfigurationKey = "Telegram:BotToken",
            MaxLength = 200,

            // 🔴 O'LIK HALQANI UZADIGAN KALIT — sabab
            //    `SettingDefinition.OverrideConfigurationKey` izohida.
            OverrideConfigurationKey = TelegramOverrideKeys.BotToken,
            OverrideReason = TelegramOverrideKeys.Reason,
        },

        new()
        {
            Key = "telegram.webhook_secret",
            Group = SettingGroup.Telegram,
            DisplayName = "Webhook siri",
            Description =
                "Telegram har yangilanishda `X-Telegram-Bot-Api-Secret-Token` sarlavhasida "
                + "qaytaradigan sir. Usiz webhook endpointi umuman ishlamaydi. "
                + "⚠️ O'zgartirgandan keyin Telegram tomonida `setWebhook` ni AYNI sir bilan "
                + "qayta chaqiring, aks holda bot yangilanishlarni qabul qilmay qo'yadi.",
            Kind = SettingValueKind.Secret,
            Format = SettingFormat.TelegramSecret,
            Source = SettingSource.Database,
            ConfigurationKey = "Telegram:WebhookSecret",
            MaxLength = 256,

            // 🔴 TOKEN BILAN JUFTLIKDA. `TelegramOptions.IsConfigured`
            //    IKKALASINI ham talab qiladi — ya'ni faqat tokenni
            //    ustidan yozish yetarli bo'lmasdi: sir buzuq qolsa
            //    integratsiya baribir "sozlanmagan" holatida turardi va
            //    tiklash yo'li yarim ochiq bo'lardi.
            OverrideConfigurationKey = TelegramOverrideKeys.WebhookSecret,
            OverrideReason = TelegramOverrideKeys.Reason,
        },

        new()
        {
            Key = "telegram.mini_app_url",
            Group = SettingGroup.Telegram,
            DisplayName = "Mini App manzili",
            Description =
                "Botdagi \"Ilovani ochish\" tugmasi shu manzilga olib boradi. "
                + "Telegram `web_app` tugmasi uchun faqat `https://` qabul qiladi — "
                + "`http://` bo'lsa Bot API BUTUN xabarni 400 bilan rad etadi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "Telegram:MiniAppUrl",
        },

        new()
        {
            Key = "telegram.bot_username",
            Group = SettingGroup.Telegram,
            DisplayName = "Bot foydalanuvchi nomi",
            Description = "`@` siz yoziladi. Frontend \"botni ochish\" havolasini shundan yasaydi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "Telegram:BotUsername",
            MaxLength = 100,
        },

        new()
        {
            Key = "telegram.api_base_url",
            Group = SettingGroup.Telegram,
            DisplayName = "Bot API manzili",
            Description =
                "Odatda `https://api.telegram.org`. Katta yuklamada lokal "
                + "`telegram-bot-api` serveriga yo'naltiriladi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Environment,
            ConfigurationKey = "Telegram:ApiBaseUrl",
            DefaultValue = "https://api.telegram.org",
            ReadOnlyReason =
                "🔴 XAVFSIZLIK. Bot tokeni so'rov MANZILINING ICHIDA yuboriladi "
                + "(`/bot<token>/sendMessage`). Manzil paneldan boshqarilsa, panelga kirgan "
                + "odam uni o'z serveriga yo'naltirib, BIRINCHI xabar bilan birga TOKENNI "
                + "qo'lga kiritardi — ya'ni tokenni panelda almashtirish himoyasi ham "
                + "ma'nosiz bo'lardi. Manzil serverda, muhit o'zgaruvchisida qoladi.",
        },

        // ================================================================ LIVEKIT

        new()
        {
            Key = "livekit.url",
            Group = SettingGroup.LiveKit,
            DisplayName = "O'z server: ichki manzil",
            Description =
                "Backend LiveKit serveriga ulanadigan manzil (Docker tarmog'ida "
                + "`http://livekit:7880`). ⚠️ Xato qiymatda jonli dars ochilmaydi va "
                + "`/health/ready` LiveKit'ni «degraded» deb ko'rsatadi — panel esa "
                + "ishlab turadi, ya'ni qiymat shu yerdan qaytariladi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,

            // ════════════════════════════════════════════════════════════
            // 🔴 2026-08-14: `Environment` -> `Database`.
            // ════════════════════════════════════════════════════════════
            //
            // ESKI SABAB VA U QANDAY YOPILDI: kalit muhitga qotirilgan edi,
            // chunki `LiveKitHealthCheck` manzilni `IConfiguration` dan
            // TO'G'RIDAN-TO'G'RI o'qirdi — bazadan boshqarilsa probe bir
            // manzilni, token esa boshqasini ko'rsatib, "sog'lom, lekin
            // dars ochilmaydi" degan chalg'ituvchi holat paydo bo'lardi.
            // Endi sog'liq tekshiruvi ham `IRuntimeOptions<LiveKitOptions>`
            // ni o'qiydi, ya'ni probe va token BITTA kesimning BITTA
            // maydonidan oziqlanadi va ajrala olmaydi.
            //
            // IKKINCHI SABAB ("tarmoq topologiyasi — deploy qarori") ham
            // qayta ko'rildi: `storage.service_url` AYNI turkumdagi qiymat
            // (`http://minio:9000`) va u loyiha egasining "ulanish joylari
            // panel orqali boshqarilsin" talabi bilan allaqachon bazaga
            // o'tkazilgan. Ikki xil qoida bo'lishi izohsiz qolardi.
            //
            // 🔴 NIMA UCHUN QULFLANISH XAVFI YO'Q (`security.*` dan FARQI):
            // xato qiymat faqat LiveKit'ni o'chiradi — panel, kirish va
            // qolgan hamma narsa ishlayveradi, ya'ni qiymatni O'SHA
            // paneldan qaytarib bo'ladi. `livekit.public_url` esa ATAYLAB
            // muhitda qoldirildi: u sertifikat/DNS bilan juftlashgan.
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:Url",

            // Bo'shatish faqat "standart qiymatga qaytarish" orqali —
            // bo'sh manzil butun jonli darsni jimgina o'chirardi
            // (`storage.service_url` dagi AYNI ehtiyot chorasi).
            MinLength = 1,
        },

        new()
        {
            Key = "livekit.public_url",
            Group = SettingGroup.LiveKit,
            DisplayName = "O'z server: brauzer uchun manzil",
            Description =
                "O'quvchi brauzeri ulanadigan manzil. HTTPS sahifadan `ws://` ga ulanishni "
                + "brauzer bloklaydi — prod'da `wss://` bo'lishi shart.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Environment,
            ConfigurationKey = "LiveKit:PublicUrl",
            ReadOnlyReason =
                "Manzil sertifikat va DNS bilan birga o'zgaradi — ya'ni u DEPLOY qarori, "
                + "biznes qarori emas. Xato qiymat butun jonli darsni to'xtatardi va buni "
                + "faqat dars boshlanganda bilardik. " + StartupBoundReason,
        },

        new()
        {
            Key = "livekit.api_key",
            Group = SettingGroup.LiveKit,
            DisplayName = "O'z server: API kalit nomi",
            Description =
                "LiveKit serveridagi `LIVEKIT_KEYS` dagi kalit nomi (masalan `devkey`). "
                + "⚠️ Kalit nomi va siri LiveKit serveridagi qiymat bilan JUFTLIKDA ishlaydi: "
                + "ikkalasini AYNI paytda, server sozlamasi bilan birga almashtiring.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:ApiKey",

            // Bo'sh kalit nomi tokenning `iss` claim'ini bo'shatib qo'yardi va
            // LiveKit tokenni XATO BERMASDAN rad etardi — o'quvchi shunchaki
            // "ulanmadi" holatida qolardi. `ValidateOnStart` dagi
            // `[Required]` ning yozish paytidagi ekvivalenti.
            MinLength = 1,
            MaxLength = 100,
        },

        new()
        {
            Key = "livekit.api_secret",
            Group = SettingGroup.LiveKit,
            DisplayName = "O'z server: API siri",
            Description =
                "Jonli dars tokenlarini imzolash kaliti (HS256, kamida 32 belgi). "
                + "⚠️ LiveKit serveridagi qiymat bilan AYNAN bir xil bo'lishi shart — "
                + "mos kelmasa hamma jonli dars bir zumda uziladi.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:ApiSecret",

            // `LiveKitOptions.MinSecretLength` bilan AYNI raqam: ilgari uni
            // `ValidateOnStart` qo'riqlardi, endi paneldan ham qisqa kalit
            // yozib bo'lmasin.
            MinLength = 32,
        },

        // ---------------------------------------------------------------- LIVEKIT CLOUD (zaxira yo'l)
        //
        // ★ NIMA UCHUN (2026-09-21): o'z serverimizdagi LiveKit'da ovoz
        //   uzilishlari to'xtamadi va loyiha egasi VAQTINCHA LiveKit Cloud'ga
        //   o'tib turishni so'radi — deploy qilmasdan, PANELDAN. Shuning
        //   uchun Cloud kalitlari o'z serverimiz kalitlarining USTIGA
        //   yozilmaydi, YONIDA alohida turadi: qaytish ham bitta tanlov.
        //
        // ★ ALMASHTIRISH BITTA JOYDA: `RuntimeLiveKitOptions.Compose`.
        //   Token, egress, xona boshqaruvi, webhook va sog'liq tekshiruvi
        //   HAMMASI `IRuntimeOptions<LiveKitOptions>` ni o'qiydi — ya'ni
        //   ular qaysi server ishlatilayotganini bilmaydi ham.
        //
        // 🔴 YARIM SOZLANGAN CLOUD'GA O'TIB BO'LMAYDI: `SettingCoupling`
        //   dagi faollashtirish qoidasi `Cloud` tanlovini to'plam TO'LIQ
        //   bo'lmaguncha rad etadi, Cloud ishlab turganda esa to'plamni
        //   bo'shatishni ham rad etadi. Aks holda bitta bosish BARCHA
        //   jonli darslarni jimgina o'chirardi.

        new()
        {
            Key = "livekit.provider",
            Group = SettingGroup.LiveKit,
            DisplayName = "Qaysi server ishlatilsin",
            Description =
                "`SelfHosted` — o'z serverimizdagi LiveKit (yuqoridagi sozlamalar). "
                + "`Cloud` — LiveKit Cloud (pastdagi sozlamalar; avval ularni to'ldiring). "
                + "O'zgarish YANGI ulanishlarga darhol ta'sir qiladi. "
                + "⚠️ Ayni paytda davom etayotgan dars ESKI serverda qoladi: yangi "
                + "kirganlar boshqa serverga tushib, bir-birini ko'rmaydi. Shuning "
                + "uchun faqat darslar orasida almashtiring, dars ketayotgan bo'lsa — "
                + "hamma sahifani yangilasin. "
                + "⚠️ Cloud'da dars yozuvi (egress) ham Cloud'da ishlaydi va alohida "
                + "hisoblanadi (pullik).",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:Provider",
            Choices = [LiveKitProviders.SelfHosted, LiveKitProviders.Cloud],
            DefaultValue = LiveKitProviders.SelfHosted,
        },

        new()
        {
            Key = "livekit.close_room_on_end",
            Group = SettingGroup.LiveKit,
            DisplayName = "Dars tugaganda xonani yopish",
            Description =
                "Yoqilgan bo'lsa dars yakunlanganda (ustoz tugmasi yoki avto-yakunlash) "
                + "LiveKit xonasi va uning ichki guruh xonalari DARHOL yopiladi — hamma "
                + "ishtirokchi uziladi. O'chirilsa xona oxirgi odam chiqqandan 5 daqiqa "
                + "keyin o'zi yopiladi (eski xatti-harakat), ya'ni tokeni hali amal "
                + "qilayotgan o'quvchi dars tugagach ham xonada qolishi mumkin.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,

            // ★ 2026-10-31: STANDART — YOQIQ (livekit-review 3-risk, DEPLOY_UBUNTU
            //   Ilova A 4-risk). Kalit faqat ORQAGA QAYTISH yo'li: xona yopilishi
            //   yozuv egress'ini ham tugatadi (u xona yopilganda faylni yakunlaydi);
            //   kutilmagan nosozlik ko'rinsa deploysiz o'chirish mumkin.
            DefaultValue = "true",
        },

        new()
        {
            Key = "livekit.cloud_url",
            Group = SettingGroup.LiveKit,
            DisplayName = "Cloud: loyiha manzili",
            Description =
                "LiveKit Cloud loyihasining manzili — Cloud panelidagi «Settings → "
                + "Project» dan (masalan `wss://zinnur-abc123.livekit.cloud`). "
                + "`https://` ko'rinishida kiritilsa ham bo'ladi: brauzer uchun "
                + "`wss://`, backend uchun `https://` avtomatik yasaladi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:CloudUrl",
            MaxLength = 300,
        },

        new()
        {
            Key = "livekit.cloud_api_key",
            Group = SettingGroup.LiveKit,
            DisplayName = "Cloud: API kalit",
            Description =
                "Cloud panelidagi «Settings → Keys» dan yaratilgan kalit nomi "
                + "(`API...` bilan boshlanadi).",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:CloudApiKey",
            MaxLength = 100,
        },

        new()
        {
            Key = "livekit.cloud_api_secret",
            Group = SettingGroup.LiveKit,
            DisplayName = "Cloud: API siri",
            Description =
                "O'sha kalitning siri. Cloud uni FAQAT yaratilgan paytda bir marta "
                + "ko'rsatadi — yo'qolsa yangi kalit yarating.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Database,
            ConfigurationKey = "LiveKit:CloudApiSecret",

            // `livekit.api_secret` bilan AYNI sabab: HS256 kaliti 32 baytdan
            // qisqa bo'lmasin (`LiveKitOptions.MinSecretLength`).
            MinLength = 32,
        },

        // ================================================================ OMBOR

        new()
        {
            Key = "storage.service_url",
            Group = SettingGroup.Storage,
            DisplayName = "Ombor manzili",
            Description =
                "S3 mos xizmat manzili (Cloudflare R2 yoki MinIO). "
                + "⚠️ Manzil bilan REGION birga o'zgaradi: MinIO odatda `us-east-1`, "
                + "R2 esa `auto`. Mos kelmasa ombor 403 `SignatureDoesNotMatch` beradi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:ServiceUrl",

            // Bo'shatish faqat "standart qiymatga qaytarish" orqali — aks holda
            // ishlab turgan omborni bitta tasodifiy bo'sh saqlash bilan
            // o'chirib qo'yish mumkin bo'lardi (izoh: `SettingCoupling`).
            MinLength = 1,
        },

        new()
        {
            Key = "storage.public_url",
            Group = SettingGroup.Storage,
            DisplayName = "Brauzer uchun ombor manzili",
            Description =
                "Dars yozuvining imzolangan ko'rish havolasi SHU manzildan quriladi. "
                + "Bo'sh qoldirilsa yuqoridagi «Ombor manzili» ishlatiladi. "
                + "⚠️ Dev'da ular FARQ QILADI: backend omborga Docker tarmog'i ichidan "
                + "(`http://minio:9000`) boradi, brauzer esa faqat host portini "
                + "(`http://localhost:9010`) ko'radi. "

                // ═══════════════════════════════════════════════════════
                // 🔴 ENG QIMMAT TUZOQ — U AYNAN SHU MAYDONDA YASHIRINGAN
                //
                // Xato qiymat 500 ham, 400 ham bermaydi: brauzer omborga
                // BORADI va 403 oladi. Ya'ni sozlama xatosi "video
                // ochilmayapti" ko'rinishida chiqadi va uni Egress,
                // kalitlar yoki tarmoqdan qidirish bilan kunlar
                // yo'qotiladi. Ogohlantirish PANELDA turishi shart —
                // qidiruv aynan o'sha yerdan boshlanadi.
                // ═══════════════════════════════════════════════════════
                + "🔴 XATO MANZIL «JIM 403» BERADI. S3 imzosi (SigV4) URL'ning "
                + "HOST qismini ham imzolaydi: bu yerdagi manzil ombor haqiqatan "
                + "javob beradigan manzil bilan mos kelmasa, havola TO'G'RI "
                + "imzolangan bo'lsa-da ombor uni rad etadi. Xato serverning "
                + "logida KO'RINMAYDI (so'rov bizga umuman kelmaydi) — "
                + "foydalanuvchi faqat «video ochilmadi» deb ko'radi. "
                + "R2 uchun to'g'ri qiymat — S3 API manzili: "
                + "`https://<hisob>.r2.cloudflarestorage.com`. "

                // ═══════════════════════════════════════════════════════
                // 🔴 2026-08-24: "yoki bucket'ga ulangan o'z domeningiz"
                // degan jumla BU YERDAN OLIB TASHLANDI — u NOTO'G'RI edi
                // va aynan yuqorida ogohlantirilgan "jim 403" ga olib
                // borardi.
                //
                // SABAB: R2 ning custom domeni (`media.maktab.uz`) S3 API
                // EMAS — u imzolangan so'rovni tekshirmaydi. Ikkala
                // natija ham yaroqsiz:
                //   • bucket ochiq bo'lsa — fayl imzosiz ham beriladi,
                //     ya'ni muddat, to'lov darvozasi va ruxsat
                //     tekshiruvi UMUMAN ishlamaydi (havolani ushlagan
                //     har kim ko'radi);
                //   • bucket yopiq bo'lsa — har bir havola rad etiladi.
                //
                // ★ CDN KERAK BO'LSA yechim boshqa: `IMediaStorage`
                //   izohidagi yo'l (alohida domen orqali proksi), bu
                //   maydon emas.
                // ═══════════════════════════════════════════════════════
                + "🔴 CUSTOM DOMEN (masalan `media.maktab.uz`) YOZILMAYDI: R2 ning "
                + "custom domeni S3 API emas va imzoni TEKSHIRMAYDI — bucket ochiq "
                + "bo'lsa havola imzosiz ham ishlaydi (ruxsat nazorati yo'qoladi), "
                + "yopiq bo'lsa esa har bir havola rad etiladi. "
                + "✅ Eng ishonchli qiymat — BU MAYDONNI BO'SH QOLDIRISH: u holda "
                + "«Ombor manzili» ishlatiladi va imzo bilan havola doim mos keladi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,

            // ═══════════════════════════════════════════════════════════
            // ★★ 2026-08-13: `Environment` DAN `Database` GA O'TKAZILDI.
            //
            // Loyiha egasining talabi: *"cloudflareni ham ulanish
            // joylarini admin panel orqali boshqaradigan qilib ket"*.
            // Cloudflare R2 uchun AYNAN shu maydon — yozuvlarni KO'RISH
            // uchun ulanish nuqtasi.
            //
            // ── ESKI SABAB VA UNGA JAVOB (o'chirilmaydi) ──────────────
            //
            // Eski `ReadOnlyReason` ikki dalilga tayanardi:
            //
            //  1) "Bu DEPLOY qarori: DNS va sertifikat bilan birga
            //     o'zgaradi." — ⚠️ TO'G'RI, LEKIN AYNAN SHU SABABDAN
            //     PANELDA BO'LISHI KERAK. Domen o'zgarganda bugungi
            //     yagona yo'l — `.env` ni tahrirlab QAYTA JOYLASHTIRISH.
            //     Ya'ni eng shoshilinch daqiqada eng sekin yo'l; ayni
            //     mulohaza `storage.access_key` uchun allaqachon qabul
            //     qilingan edi (u ham paneldan aylantiriladi).
            //
            //  2) 🔴 "Panelga kirgan odam yozuvlar oqimini o'z serveriga
            //     burib yubora olardi." — ⚠️ BU DALIL IZCHIL EMAS EDI.
            //     Panelga kirgan odam ALLAQACHON `storage.service_url`,
            //     `storage.bucket`, `storage.access_key` va
            //     `storage.secret_key` ni boshqaradi (hammasi
            //     `Database`), ya'ni yozuvlarni O'Z omboriga YOZDIRA
            //     oladi. Faqat KO'RISH manzilini yopib qo'yish hech
            //     qanday xavfsizlik bermasdi — u faqat qayta
            //     joylashtirish majburiyatini qo'shardi. Bu yerdagi
            //     haqiqiy chegara — `Admin` roli va `AppSettings` auditi,
            //     `Source` emas.
            //
            // ★ `livekit.public_url` DAN FARQI SHUNDA: u brauzerning
            //   WebSocket ulanishi (jonli dars) va u sog'liq tekshiruvi
            //   bilan juftlashgan (`RuntimeLiveKitOptions` izohi). Bu
            //   maydon esa faqat imzolangan havolaning host qismi —
            //   hech qanday probe unga qaramaydi.
            // ═══════════════════════════════════════════════════════════
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:PublicUrl",

            // MinLength YO'Q: bo'sh qiymat MA'NOLI — u "«Ombor manzili»
            // ishlatilsin" degani (`RuntimeStorageOptions.Compose`). Boshqa
            // `Storage:*` kalitlaridan farqi shu, shuning uchun u
            // `SettingCoupling` ning majburiy to'plamiga ham kirmaydi.
        },

        new()
        {
            Key = "storage.bucket",
            Group = SettingGroup.Storage,
            DisplayName = "Bucket nomi",
            Description =
                "Fayllar yoziladigan bucket. ⚠️ O'zgartirilsa ALLAQACHON yuklangan fayllar "
                + "topilmay qoladi (ular eski bucket'da qolgan) — o'quvchining topshirgan ishi "
                + "yo'qolgandek ko'rinadi. Faqat ombor ko'chirilganda o'zgartiring.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:Bucket",
            MinLength = 1,
            MaxLength = 100,
        },

        new()
        {
            Key = "storage.access_key",
            Group = SettingGroup.Storage,
            DisplayName = "Kirish kaliti",
            Description =
                "Ombor uchun `AccessKey` (S3 imzosining ochiq qismi). "
                + "★ R2 kalitlari aylantirilganda (rotate) SHU YERDAN almashtiriladi — "
                + "qayta joylashtirish kutish shart emas.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:AccessKey",
        },

        new()
        {
            Key = "storage.secret_key",
            Group = SettingGroup.Storage,
            DisplayName = "Maxfiy kalit",
            Description =
                "Ombor uchun `SecretKey`. S3 imzosi shu bilan hisoblanadi. "
                + "⚠️ Xato qiymatda ombor 403 `SignatureDoesNotMatch` qaytaradi va fayl "
                + "yuklash 503 bo'lib qoladi — kalitni juftligi bilan birga almashtiring.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:SecretKey",
        },

        new()
        {
            Key = "storage.region",
            Group = SettingGroup.Storage,
            DisplayName = "Region",
            Description =
                "R2 uchun `auto`, AWS S3 uchun haqiqiy region (`eu-central-1`), "
                + "MinIO uchun odatda `us-east-1`. Qiymat S3 IMZOSIGA kiradi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "Storage:Region",
            DefaultValue = "auto",

            // Bo'sh region imzo zanjirini buzadi va har so'rov 403 bilan
            // qaytardi — sababi esa hech qayerda ko'rinmasdi.
            MinLength = 1,
            MaxLength = 50,
        },

        new()
        {
            Key = "storage.key_prefix",
            Group = SettingGroup.Storage,
            DisplayName = "Kalit prefiksi",
            Description = "Bitta bucket ichida modullarni ajratish uchun papka nomi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Environment,
            ConfigurationKey = "Storage:KeyPrefix",
            DefaultValue = "submissions",
            MaxLength = 100,
            ReadOnlyReason =
                "Prefiks — ombor ICHIDAGI joylashuv sxemasi, kirish ma'lumoti emas: uni "
                + "aylantirish kerak bo'lmaydi, o'zgartirilsa esa ALLAQACHON yuklangan "
                + "fayllarga yo'l uziladi (ular eski prefiks bilan yozilgan). Boshqa "
                + "`Storage:*` kalitlaridan farqli o'laroq bu qiymat ishga tushishda "
                + "o'qiladi. " + StartupBoundReason,
        },

        // ================================================================ O'QUV KONTENTI

        new()
        {
            Key = "lesson.video_max_mb",
            Group = SettingGroup.Content,
            DisplayName = "Dars videosi hajmi (MB)",
            Description =
                "Bitta video QISMI shu hajmdan oshmasligi kerak. Dars bir necha qismga "
                + "bo'linadi, ya'ni chegara BUTUN darsga emas, har faylga tegishli. "
                + "Oshsa server 413 qaytaradi. "
                + "⚠️ Qiymatni oshirishdan oldin nginx'dagi `client_max_body_size` ni "
                + "tekshiring — u kichik bo'lsa so'rov API'ga umuman yetib bormaydi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            ConfigurationKey = "Lessons:VideoMaxMb",
            DefaultValue = "1024",

            // Pastki chegara 1 MB: nol yoki manfiy qiymat yuklashni butunlay
            // o'chirib qo'yardi va sabab UI'da "413" dan boshqa hech narsa
            // bo'lmasdi.
            Minimum = 1m,

            // ★ YUQORI CHEGARA — SHUNCHAKI "aql bovar qilmaydigan qiymat"
            //   FILTRI EMAS. So'rov tanasining QAT'IY yuqori chegarasi
            //   (`LessonAssetsController.MaxUploadBytes`) AYNAN shu raqamdan
            //   kelib chiqadi: ASP.NET multipart faylni MODEL BOG'LASHDA,
            //   ya'ni bizning kodimizdan OLDIN vaqtinchalik diskka
            //   buferlaydi. Ya'ni administrator qo'yadigan eng katta qiymat
            //   = eng yomon holatdagi disk sarfi. 2048 MB — bir dars qismi
            //   uchun yetarlicha ko'p va disk uchun hamon xavfsiz.
            Maximum = 2048m,
        },

        new()
        {
            Key = "lesson.image_max_mb",
            Group = SettingGroup.Content,
            DisplayName = "Imtihon rasmi hajmi (MB)",
            Description =
                "Imtihon darsiga yuklanadigan bitta rasm shu hajmdan oshmasligi kerak. "
                + "Skaner qilingan A4 varaq odatda 1-3 MB. Oshsa server 413 qaytaradi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            ConfigurationKey = "Lessons:ImageMaxMb",
            DefaultValue = "10",
            Minimum = 1m,

            // 100 MB — rasm uchun aniq xato belgisi (bunday "rasm" amalda
            // yo'q). Chegarani ochiq qoldirish imtihon rasmi yo'lini video
            // yuklash yo'liga aylantirib qo'yardi.
            Maximum = 100m,
        },

        // ================================================================ DARS YOZUVLARI (R5)

        new()
        {
            Key = "recordings.visible_to_students",
            Group = SettingGroup.Content,
            DisplayName = "Dars yozuvlari o'quvchilarga ochiq",
            Description =
                "O'chirilsa \"Dars yozuvlari\" BO'LIMI o'quvchilar uchun BUTUNLAY yopiladi: "
                + "ro'yxat bo'shaydi, \"O'quv\" ekranidagi kirish kartochkasi yo'qoladi va "
                + "eski havola bilan ochishga urinish ham rad etiladi. "
                + "⚠️ Yozib olishning O'ZIGA TEGMAYDI — darslar baribir yoziladi va o'quv "
                + "bo'limi ularni ko'raveradi; faqat o'quvchiga ko'rsatilmaydi. "
                + "★ Bu — ENG QO'POL kalit. Bitta guruhni yopish uchun guruh tahririda "
                + "\"Yozuvlar o'quvchilarga ochiq\", bitta darsni yopish uchun esa "
                + "yozuvlar ro'yxatidagi tugma ishlatiladi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            DefaultValue = "true",
        },

        /* ================================================================
           YOZUV QUVURI v2 — TREK TUTIB OLISH + TUNGI MONTAJ
           (SPEC-RECORDING-V2 §2.7)

           ★ NIMA UCHUN HAMMASI `Database`: yoyish rejasi (SPEC §5.10)
             BOSQICHMA-BOSQICH va uning har bir qadami — deploysiz
             o'zgarish. Bittasi ham muhitga bog'lansa, "guruh 7 ni yoqib
             ko'ramiz" degan qadam reliz kutishga aylanardi va orqaga
             qaytish yo'li ham (kalitni o'chirish) shu bilan yo'qolardi.

           ★ HAMMASI `Content` guruhida: bu O'QUV qarorlari (qaysi guruh
             qaysi mexanizm bilan yoziladi, sifat qanday), OMBOR yoki
             LIVEKIT ulanish sozlamalari emas. `lesson.video_max_mb`
             uchun yozilgan AYNI mulohaza. */

        new()
        {
            Key = "recordings.track_pipeline_enabled",
            Group = SettingGroup.Content,
            DisplayName = "Yangi yozuv quvuri (tungi montaj) yoqilgan",
            Description =
                "Dars davomida faqat ARZON tutib olish (video treklar + bitta "
                + "aralashtirilgan ovoz), og'ir kodlash esa KECHASI bajariladi. "
                + "🔴 BU — FAVQULODDA TORMOZ. O'chirilsa yangi usuldagi yozuv UMUMAN "
                + "yaratilmaydi va tungi montaj yangi ish olmaydi — guruh sozlamasida "
                + "nima turgani AHAMIYATSIZ. Guruhlar keyingi darsdan boshlab eski "
                + "usulga qaytadi (deploy ham, migratsiya ham kerak emas). "
                + "⚠️ Yoqish o'z-o'zidan hech narsani o'zgartirmaydi: guruh ham "
                + "tanlangan bo'lishi kerak (guruh tahriridagi \"Yozuv usuli\" yoki "
                + "pastdagi solishtiruv ro'yxati).",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,

            // 🔴 STANDART — O'CHIQ, VA BU MAJBURIY (SPEC §5.10, P1/P2).
            //    Quvur "o'rnatilgan, lekin o'chiq" holatda yetkaziladi:
            //    migratsiya prod'ga chiqqan kuni hech bir darsning yozuvi
            //    o'zgarmaydi. `chat.retention_enabled` dagi AYNI mulohaza.
            DefaultValue = "false",
        },

        new()
        {
            Key = "recordings.track_pipeline_shadow_groups",
            Group = SettingGroup.Content,
            DisplayName = "Ikkala usulda yoziladigan guruhlar (solishtiruv)",
            Description =
                "Vergul bilan ajratilgan guruh Id'lari — bu guruhlarning darsi "
                + "BIR VAQTDA ikkala usulda ham yoziladi va bitta darsdan IKKITA "
                + "yozuv qatori chiqadi. Maqsad — eski va yangi faylni yonma-yon "
                + "solishtirish. Bo'sh bo'lsa hech kim (odatiy holat). "
                + "⚠️ Ro'yxat guruh sozlamasidan USTUN: bu yerda turgan guruh "
                + "\"Yozuv usuli\" da nima tanlanganidan qat'i nazar ikkala faylni "
                + "ham oladi. Yuqoridagi kalit o'chiq bo'lsa ro'yxat ishlamaydi. "
                + "★ Solishtiruv tugagach ro'yxatni BO'SHATING: aks holda o'sha "
                + "guruh mangu ikki barobar joy va protsessor sarflaydi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,

            // ★ BO'SH — "hech kim". Yaroqsiz yoki mavjud bo'lmagan Id
            //   e'tiborsiz qoldiriladi (log'da ogohlantirish bilan), ya'ni
            //   bu maydonga tushib qolgan probel yoki qo'sh vergul hech
            //   qachon dars boshlashni yiqita olmaydi.
            DefaultValue = "",

            // 100 belgi — SPEC §2.7 dagi chegara. Bu ~20 ta guruh Id'si,
            // ya'ni "vaqtinchalik solishtiruv ro'yxati" uchun yetarlicha
            // ko'p va "butun markazni shu yerdan boshqarish" uchun ataylab
            // kam: doimiy tanlov guruh USTUNIDA turishi kerak.
            MaxLength = 100,
        },

        new()
        {
            Key = "recordings.compose_window_start",
            Group = SettingGroup.Content,
            DisplayName = "Tungi montaj oynasi — boshlanishi (HH:mm)",
            Description =
                "Yig'ish AYNAN shu vaqtdan boshlab ishlaydi (mahalliy vaqt — "
                + "jadval zonasi bilan bir xil). Kodlash protsessorni to'liq band "
                + "qiladi, shuning uchun u dars vaqtiga tushmasligi kerak.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            DefaultValue = "00:00",

            // Shakl QAT'IY `HH:mm` (`RecordingCompositionWindow.Parse`):
            // "9:00" o'qilmaydi va jimgina standartga tushardi. Uzunlik
            // chegarasi buni SAQLASH paytida, xodim ko'z o'ngida ushlaydi.
            MinLength = 5,
            MaxLength = 5,
        },

        new()
        {
            Key = "recordings.compose_window_end",
            Group = SettingGroup.Content,
            DisplayName = "Tungi montaj oynasi — tugashi (HH:mm)",
            Description =
                "🔴 QAT'IY TO'XTASH: shu vaqtda ishlayotgan kodlash UZILADI va "
                + "yozuv keyingi kechaga qoladi (ish yo'qolmaydi, eng eskisi "
                + "birinchi bo'lib olinadi). Oxiriga 30 daqiqa qolganda yangi ish "
                + "umuman boshlanmaydi. "
                + "⚠️ Boshlanish bilan TENG qo'yilsa oyna YOPIQ hisoblanadi va "
                + "hech narsa yig'ilmaydi — \"sutka bo'yi\" degani EMAS.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            DefaultValue = "09:00",
            MinLength = 5,
            MaxLength = 5,
        },

        new()
        {
            Key = "recordings.compose_preset",
            Group = SettingGroup.Content,
            DisplayName = "Montaj tezligi (x264 preset)",
            Description =
                "Sekinroq preset AYNI sifatda kichikroq fayl beradi, lekin kodlash "
                + "uzoqroq davom etadi. "
                + "⚠️ Bu serverda O'LCHANGAN (2026-09-07 kechasi): `medium` bilan "
                + "kunlik ~9.5 soatlik manba 9 soatlik tungi oynaga SIG'MAYDI. "
                + "Sifatni oshirishdan oldin oynaning haqiqatan bo'shligiga ishonch "
                + "hosil qiling — aks holda darslar montajsiz qoladi.",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,

            // ── STANDART `medium` EMAS, `veryfast` (2026-09-08) ──────────
            //
            // SPEC §10, Qaror 2 `medium` ni tanlagan edi va sabab
            // ARIFMETIK edi: `slow` tungi oynaga sig'maydi. O'sha
            // arifmetika endi O'LCHOV bilan almashdi va u `medium` ni ham
            // rad etadi:
            //
            //   • 88 daqiqalik yozuv (146) `medium` da 29 daqiqa oldi —
            //     va u ENG ARZON holat edi (tasvirsiz, qora fon);
            //   • ekran ulashilgan 65 daqiqalik yozuv (147) ikki soatdan
            //     ko'p ishlab, oyna yopilguncha TUGAMADI;
            //   • kunlik manba ~9.5 soat, oyna esa 9 soat.
            //
            // Ya'ni `medium` bilan navbat HAR KUNI ortda qoladi va bu
            // 2026-09-05..08 da aynan shunday bo'ldi. `veryfast` ~3-5
            // barobar tez; narxi — fayl ~30% kattaroq (88 daqiqa uchun
            // 93 MB o'rniga ~125 MB), CRF esa o'zgarmagani uchun ko'zga
            // ko'rinadigan sifat farqi darс videosida sezilmaydi.
            //
            // ⚠️ BU FAQAT STANDART: paneldagi tanlov DOIM ustun turadi.
            // Server kuchaytirilsa yoki oyna kengaytirilsa, sifatni
            // paneldan ko'tarish mumkin — kod o'zgartirilmaydi.
            //
            // Ro'yxat SEKINLASHISH tartibida.
            Choices = ["veryfast", "faster", "fast", "medium", "slow"],
            DefaultValue = "veryfast",
        },

        new()
        {
            Key = "recordings.compose_crf",
            Group = SettingGroup.Content,
            DisplayName = "Montaj sifati (x264 CRF)",
            Description =
                "Kichik raqam — yaxshiroq sifat va KATTA fayl; katta raqam — "
                + "aksincha. 24 — 720p dars videosi uchun yetarli (ekrandagi matn "
                + "o'qiladi), 21 — eski 1080p sifati. "
                + "Har 6 birlik taxminan fayl hajmini ikki barobar o'zgartiradi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,

            // ★ 2026-10-31: 21 → 24 (720p15 bilan birga, livekit-review §4).
            //   Bitreyt chegarasi (`-maxrate`) ATAYLAB yo'q: CRF murakkab
            //   kadrga (ekrandagi mayda matn) kerakli bitni baribir beradi,
            //   chegara esa aynan o'sha kadrni xiralashtirardi.
            //   ORQAGA QAYTISH: panelda 21.
            DefaultValue = "24",

            // 🔴 CHEGARALAR — HALOKATGA QARSHI TO'SIQ, "aql bovar qilmaydigan
            //    qiymat" filtri EMAS. `crf=0` yo'qotishsiz kodlash, ya'ni
            //    bitta darsdan o'nlab gigabayt va to'lgan disk; 28 dan
            //    yuqorisi esa slayddagi matnni o'qib bo'lmaydigan qiladi,
            //    ya'ni yozuvni maqsadidan mahrum etadi.
            //
            // ⚠️ Chegara IKKI joyda: bu yerda (yozishda 400) va
            //    `RecordingCompositionRunner` da (`Math.Clamp`). Nusxa
            //    ataylab — qiymatni `AppSettings` jadvaliga qo'lda yozib
            //    qo'yish mumkin, ffmpeg esa buni tekshirmaydi.
            Minimum = 16m,
            Maximum = 28m,
        },

        /* ================================================================
           MONTAJ CHIQISHI — O'LCHAM, KADR, OVOZ (2026-10-31)

           ★ NIMA UCHUN: tungi montaj server CPU'sining eng katta
             iste'molchisi. 1080p30 + AAC 128k stereo 30 guruhda tungi
             oynaga sig'maydi (livekit-review §3–4). Standart endi 720p,
             15 fps, CRF 24, 64k mono — taxminan 4–6 barobar kam CPU va
             2–4 barobar kichik fayl.

           🔴 ORQAGA QAYTISH (deploysiz, keyingi kechadan): 1080p / 30 /
             CRF 21 / 128 / stereo. Kod standarti:
             `CompositionPlanSettings.Legacy1080p`. */

        new()
        {
            Key = "recordings.compose_resolution",
            Group = SettingGroup.Content,
            DisplayName = "Montaj o'lchami",
            Description =
                "Tayyor dars videosining o'lchami. `720p` (1280x720) — standart: "
                + "ustoz kamerasi baribir 720p, ekrandagi matn o'qiladi, kodlash "
                + "~2 barobar tez. `1080p` — eski sifat (CPU va joy ko'proq). "
                + "Keyingi kechadan kuchga kiradi.",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,
            Choices = ["720p", "1080p"],
            DefaultValue = "720p",
        },

        new()
        {
            Key = "recordings.compose_fps",
            Group = SettingGroup.Content,
            DisplayName = "Montaj kadr chastotasi (fps)",
            Description =
                "Tasvirli darsning kadr chastotasi. 15 — standart (ekran ulashish "
                + "baribir 15 fps dan oshmaydi). 30 — eski qiymat, kodlash ~2 barobar "
                + "uzoq. Tasvirsiz (faqat ovoz) darsga ta'sir qilmaydi — u doim 5 fps.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "15",
            Minimum = 10m,
            Maximum = 30m,
        },

        new()
        {
            Key = "recordings.compose_audio_bitrate_kbps",
            Group = SettingGroup.Content,
            DisplayName = "Montaj ovoz bitreyti (kbit/s)",
            Description =
                "AAC ovoz sifati. 64 — nutq uchun yetarli (standart), 128 — eski qiymat.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "64",
            Minimum = 32m,
            Maximum = 192m,
        },

        new()
        {
            Key = "recordings.compose_audio_channels",
            Group = SettingGroup.Content,
            DisplayName = "Montaj ovoz kanallari",
            Description =
                "`mono` — standart: dars ovozi mikrofondan keladi va u mono. "
                + "`stereo` — eski qiymat (ikki bir xil kanal, joy ikki barobar).",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,
            Choices = ["mono", "stereo"],
            DefaultValue = "mono",
        },

        new()
        {
            Key = "recordings.audio_capture_mode",
            Group = SettingGroup.Content,
            DisplayName = "Ovozni tutib olish usuli",
            Description =
                "`RoomComposite` — XONANING ARALASHTIRILGAN ovozi: ustoz, ekran "
                + "ovozi VA O'QUVCHILAR bitta uzluksiz faylda (odatiy holat). "
                + "`TeacherTrack` — faqat ustozning mikrofoni va ekran ovozi, "
                + "o'quvchilar ESHITILMAYDI. "
                + "🔴 Ikkinchisi — ZAXIRA yo'l: uni faqat xona mikseri kutilganidan "
                + "qimmatga tushgani o'lchangan bo'lsa qo'ying. O'zgarish keyingi "
                + "darsdan kuchga kiradi, deploy kerak emas. "
                + "⚠️ Ikkala manba HECH QACHON birga ishlamaydi: aralashtirilgan "
                + "faylda ustoz allaqachon bor va uning mikrofonini ustiga qo'shish "
                + "ovozni buzilgan mikrofondek eshittirardi.",
            Kind = SettingValueKind.Choice,
            Source = SettingSource.Database,

            // ⚠️ Qiymatlar `RecordingPipeline` enum'i EMAS: ular ovoz
            //    MANBASINI bildiradi va ataylab o'qishga qulay satr
            //    bo'lib qoladi. O'quvchilarni yozib olish qarori loyiha
            //    egasiniki (SPEC §10, D1), shuning uchun standart —
            //    `RoomComposite`.
            Choices = ["RoomComposite", "TeacherTrack"],
            DefaultValue = "RoomComposite",
        },

        new()
        {
            Key = "recordings.compose_audio_offset_ms",
            Group = SettingGroup.Content,
            DisplayName = "Ovoz siljishini to'g'rilash (ms)",
            Description =
                "Montajda ovozga qo'shiladigan doimiy tuzatish. Musbat qiymat "
                + "ovozni KECHIKTIRADI, manfiy — TEZLASHTIRADI. "
                + "★ Bu — quvurning DOIMIY kechikishini to'g'rilaydigan bitta "
                + "raqam. Agar siljish dars davomida O'SIB borsa, bu boshqa "
                + "nosozlik va uni bu maydon bilan yopib bo'lmaydi. "
                + "⚠️ O'lchov qilinmaguncha 0 da qoldiring.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "0",

            // ±2 soniya — inson eshitadigan eng katta "hali ham shu dars"
            // siljishi. Undan kattasi tuzatish emas, boshqa nosozlikni
            // yashirish bo'lardi.
            Minimum = -2000m,
            Maximum = 2000m,
        },

        /* ================================================================
           YOZUVLARNI SAQLASH MUDDATI (2026-10-31, loyiha egasi qarori)

           🔴 BU KALIT MA'LUMOTNI DOIMIY O'CHIRADI — mexanizm izohi:
             `RecordingRetentionJob`. Egasining talabi: "yozuvlar 30 KUN
             saqlansin, keyin o'chirilsin" (narx va shaxsiy ma'lumot: yozuvda
             o'quvchilarning yuzi va ovozi bor).

           ★ NIMA UCHUN ALOHIDA "YOQILGAN" KALITI YO'Q (`chat.retention_*`
             dan farqli): bu yerda egasi muddatni ANIQ aytgan va u standart.
             "O'chirilmasin" degan holat amalda yo'q — R2 lifecycle qoidasi
             (ikkinchi to'siq, `docs/DEPLOY_UBUNTU.md`) baribir 31-kuni
             o'chiradi. Ikkita kalit esa "panelda 30 kun, lekin o'chiq"
             degan jimgina yolg'on holatni yaratardi. */

        new()
        {
            Key = "recordings.retention_days",
            Group = SettingGroup.Content,
            DisplayName = "Dars yozuvlari saqlanadigan muddat (kun)",
            Description =
                "🔴 Shu muddatdan ESKI yozuvlar ombordan (R2/MinIO) va ro'yxatdan "
                + "DOIMIY o'chiriladi — ularni TIKLAB BO'LMAYDI. Muddat dars tugagan "
                + "paytdan sanaladi. O'quvchi va ustoz ro'yxatida \"yozuv N kungacha "
                + "saqlanadi\" deb ko'rsatiladi. "
                + "⚠️ Omborda ikkinchi to'siq ham bor (R2 lifecycle, 31 kun): bu yerdagi "
                + "qiymatni 30 dan KATTA qilsangiz, o'sha qoidani ham uzaytiring.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "30",

            // 🔴 PASTKI CHEGARA 7 KUN — HALOKATGA QARSHI TO'SIQ: `1` yoki
            //    `0` panelda bitta xato bosish, natijasi esa KECHAGI darsning
            //    yozuvi ham yo'qolishi. Chegara vazifaning O'ZIDA ham bor
            //    (`RecordingRetentionJob.MinDays`) — sabab `chat.retention_months`
            //    dagi AYNI: qiymatni `AppSettings` ga qo'lda yozish mumkin.
            Minimum = 7m,

            // 10 yil — amalda "o'chirilmasin".
            Maximum = 3650m,
        },

        // ================================================================ GURUH CHATI
        //
        // 🔴 BU IKKI KALIT MA'LUMOTNI DOIMIY O'CHIRADI. Registrdagi boshqa
        // hech bir kalit bunday emas — shuning uchun ular alohida bo'limda
        // va ikkalasining izohi ham "nima yo'qoladi" degan savoldan
        // boshlanadi. Mexanizm izohi: `ChatRetentionJob`.

        new()
        {
            Key = "chat.retention_enabled",
            Group = SettingGroup.Chat,
            DisplayName = "Chat tarixini avtomatik o'chirish",
            Description =
                "🔴 YOQILSA guruh chatidagi eski xabarlar DOIMIY o'chiriladi va ularni "
                + "ilova orqali TIKLAB BO'LMAYDI (loyihada \"soft delete\" yo'q; yagona "
                + "zaxira — tungi `pg_dump`). O'chirish barcha guruhlarga tegishli, "
                + "arxivlanganlariga ham. "
                + "⚠️ Shaxsiy yozishmalar (yordamchi ustoz ↔ o'quvchi) va jonli dars chatiga "
                + "TEGILMAYDI — faqat guruhning doimiy chati tozalanadi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            ConfigurationKey = "Chat:RetentionEnabled",

            // ★ STANDART — O'CHIQ, VA BU ATAYLAB (eng muhim qaror shu yerda).
            //
            // Yoqilgan holda yetkazilsa, yangi versiya chiqqan kuni birinchi
            // yurishda 3 oydan eski BUTUN yozishma yo'q bo'lardi — hech kim
            // so'ramagan, hech kim ogohlantirilmagan holda. Qaytarish yo'li
            // esa faqat tungi dump. Shuning uchun funksiya TAYYOR turadi,
            // lekin uni administrator PANELDAN ongli ravishda yoqadi.
            // Yoqilgan payt log'da ham ko'rinadi (`chat-retention` vazifasi
            // har yurishda nechta qator o'chirganini yozadi).
            DefaultValue = "false",
        },

        new()
        {
            Key = "chat.retention_months",
            Group = SettingGroup.Chat,
            DisplayName = "Chat tarixi saqlanadigan muddat (oy)",
            Description =
                "Guruh chatida shu muddatdan ESKI xabarlar o'chiriladi — Telegram'dagi "
                + "avtomatik o'chirish kabi, SURILIB boruvchi oyna: 3 oy qo'yilsa, har kuni "
                + "\"3 oy oldingi\" xabarlar yo'qolib boradi. "
                + "Faqat yuqoridagi kalit yoqilgan bo'lsa ishlaydi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            ConfigurationKey = "Chat:RetentionMonths",
            DefaultValue = "3",

            // 🔴 PASTKI CHEGARA 1 OY — HALOKATGA QARSHI TO'SIQ, "aql bovar
            // qilmaydigan qiymat" filtri EMAS. `0` qo'yilsa kesim JORIY
            // ONGA to'g'ri kelardi va keyingi yurish (bir soatdan keyin)
            // butun guruh chatini, shu jumladan bugun yozilgan savollarni
            // ham o'chirib yuborardi. Bu qiymat panelda bitta xato bosishga
            // teng, natijasi esa qaytarilmaydi.
            //
            // ⚠️ Chegara IKKI joyda: bu yerda (yozishda 400 beradi va buzuq
            // saqlangan qiymat o'qishda standartga tushadi — `SettingsResolver`)
            // va vazifaning O'ZIDA (`ChatRetentionJob.MinMonths`). Nusxa
            // ataylab: sozlamani qo'lda `AppSettings` jadvaliga yozib
            // qo'yish mumkin, vazifa esa har holda o'chirish oldidan yana
            // bir marta cheklaydi.
            Minimum = 1m,

            // Yuqori chegara 120 oy (10 yil): undan uzun muddat amalda
            // "hech qachon o'chirilmasin" degani va buni yoqilgan kalit
            // bilan emas, kalitni O'CHIRIB ifodalash kerak — aks holda
            // panelda "yoqilgan" ko'rinib, hech narsa qilmaydigan holat
            // paydo bo'lardi.
            Maximum = 120m,
        },

        // ★ 24/7 YORDAMCHI — O'QUVCHI OVOZLI XABARI LIMITI (loyiha egasi,
        //   2026-11-18): *"bir kunda bitta ovozli xabar, davomiyligi
        //   1,5 minutdan oshmasin"*. Kurator har ovozni ESHITIB, ovoz bilan
        //   javob beradi — cheklovsiz bo'lsa bitta kurator navbatni
        //   ko'tara olmasdi. Faqat O'QUVCHIGA tegishli: kurator javobi
        //   cheklanmaydi. Ikkala tarifga (Milliy, Mustaqil) bir xil.
        new()
        {
            Key = "chat.voice_per_day",
            Group = SettingGroup.Chat,
            DisplayName = "O'quvchining kunlik ovozli xabari (ta)",
            Description =
                "O'quvchi yordamchi ustoziga bir kunda (Toshkent vaqti, yarim tunda yangilanadi) "
                + "shuncha ovozli xabar yubora oladi. Matn va rasm cheklanmaydi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "1",
            Minimum = 1m,
            Maximum = 50m,
        },

        // ★ HAMJAMIYAT (2026-11-21) — Mustaqil o'quvchilarning umumiy chati.
        //   STANDART O'CHIQ: o'quvchi kam paytda bo'sh xona teskari ta'sir
        //   qiladi. Xodimlar o'chiq paytda ham xonani ko'radi va yozadi —
        //   ochishdan oldin "kun savoli" bilan tayyorlab qo'yish uchun.
        new()
        {
            Key = "community.enabled",
            Group = SettingGroup.Chat,
            DisplayName = "Mustaqil o'quvchilar hamjamiyati",
            Description =
                "Obunasi faol barcha Mustaqil o'quvchilar uchun umumiy chat («Yordamchi» → «Hamjamiyat»). "
                + "Yordamchi ustozlar moderator: xabarni o'chiradi, o'quvchini vaqtincha yozishdan to'xtatadi. "
                + "Telefon raqami va havolalar avtomatik bloklanadi. O'chiq paytda xonani faqat xodimlar ko'radi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            DefaultValue = "false",
        },

        new()
        {
            Key = "chat.voice_max_seconds",
            Group = SettingGroup.Chat,
            DisplayName = "O'quvchi ovozli xabarining eng uzun davomiyligi (soniya)",
            Description =
                "Yozish shu vaqtga yetganda o'zi to'xtaydi (chat va uy vazifasi). "
                + "Chatda server ham uzunroq ovozni qabul qilmaydi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "90",
            Minimum = 15m,
            Maximum = 600m,
        },

        // ================================================================ XAVFSIZLIK

        new()
        {
            Key = "security.jwt_secret",
            Group = SettingGroup.Security,
            DisplayName = "JWT imzo kaliti",
            Description = "Kirish va yangilash tokenlari shu kalit bilan imzolanadi (HS256).",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Environment,
            ConfigurationKey = "Jwt:Secret",
            ReadOnlyReason =
                "🔴 IKKI SABAB. (1) Kalit o'zgarsa BARCHA sessiya bir zumda uziladi — dars "
                + "o'rtasida hamma tashqariga chiqarib yuborilardi. (2) Kalit bazadan "
                + "boshqarilsa, admin panelni egallagan odam O'ZI kalit qo'yib, istalgan "
                + "foydalanuvchi nomidan token qalbakilashtira olardi. Kalit faqat serverda, "
                + "muhit o'zgaruvchisida qoladi.",
        },

        new()
        {
            Key = "security.jwt_issuer",
            Group = SettingGroup.Security,
            DisplayName = "Token `iss` qiymati",
            Description = "Tokenni kim chiqarganini bildiruvchi nom. Tekshiruvda ishlatiladi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Environment,
            ConfigurationKey = "Jwt:Issuer",
            MaxLength = 100,
            ReadOnlyReason =
                "O'zgartirilsa ALLAQACHON berilgan tokenlar tekshiruvdan o'tmay qoladi — "
                + "ya'ni hamma foydalanuvchi tizimdan chiqib ketardi. " + StartupBoundReason,
        },

        new()
        {
            Key = "security.jwt_audience",
            Group = SettingGroup.Security,
            DisplayName = "Token `aud` qiymati",
            Description = "Token kim uchun berilganini bildiruvchi nom.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Environment,
            ConfigurationKey = "Jwt:Audience",
            MaxLength = 100,
            ReadOnlyReason =
                "O'zgartirilsa mavjud tokenlar rad etiladi va hamma tizimdan chiqib ketardi. "
                + StartupBoundReason,
        },

        new()
        {
            Key = "security.jwt_access_minutes",
            Group = SettingGroup.Security,
            DisplayName = "Kirish tokeni umri (daqiqa)",
            Description =
                "Kirish tokeni shuncha daqiqa yaroqli. Uzoq bo'lsa o'chirilgan xodim "
                + "shu vaqt davomida tizimda qolaveradi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Environment,
            ConfigurationKey = "Jwt:AccessMinutes",
            DefaultValue = "15",
            Minimum = 1m,
            Maximum = 1440m,
            ReadOnlyReason =
                "Bu XAVFSIZLIK oynasi: qiymatni oshirish o'g'irlangan token qancha vaqt "
                + "ishlashini uzaytiradi. Panelni egallagan odam avval shu raqamni "
                + "ko'tarib qo'yardi. " + StartupBoundReason,
        },

        new()
        {
            Key = "security.jwt_refresh_days",
            Group = SettingGroup.Security,
            DisplayName = "Yangilash tokeni umri (kun)",
            Description = "Foydalanuvchi qayta parol kiritmasdan qancha kun ishlay olishi.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Environment,
            ConfigurationKey = "Jwt:RefreshDays",
            DefaultValue = "7",
            Minimum = 1m,
            Maximum = 365m,
            ReadOnlyReason =
                "Yangilash tokeni bekor qilinmaydi, ya'ni o'g'irlangani o'z muddatigacha "
                + "ishlayveradi — muddatni uzaytirish to'g'ridan-to'g'ri xavfni oshiradi. "
                + StartupBoundReason,
        },

        new()
        {
            Key = "security.postgres_connection",
            Group = SettingGroup.Security,
            DisplayName = "Postgres ulanish satri",
            Description = "Ma'lumotlar bazasiga ulanish (host, foydalanuvchi, parol).",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Environment,
            ConfigurationKey = "ConnectionStrings:Postgres",
            ReadOnlyReason =
                "🔴 TOVUQ VA TUXUM: sozlamalar bazada saqlanadi, bazaga ulanish esa aynan "
                + "shu satr orqali bo'ladi. Uni bazadan o'qib bo'lmaydi. Xato qiymat "
                + "yozilsa tizim o'zini o'zi butunlay qulflab qo'yardi va faqat serverga "
                + "kirib tuzatish mumkin bo'lardi.",
        },

        new()
        {
            Key = "security.redis_connection",
            Group = SettingGroup.Security,
            DisplayName = "Redis ulanish satri",
            Description = "Sessiya holati, onlayn ro'yxati va chat uchun Redis manzili.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Environment,
            ConfigurationKey = "ConnectionStrings:Redis",
            ReadOnlyReason =
                "Ulanish ilova ishga tushganda BIR MARTA ochiladi va butun umr davomida "
                + "qayta ishlatiladi. Bundan tashqari manzil o'zgarsa barcha sessiya holati "
                + "va onlayn ro'yxati yo'qolardi. " + StartupBoundReason,
        },

        new()
        {
            Key = "security.sentry_dsn",
            Group = SettingGroup.Security,
            DisplayName = "Sentry DSN",
            Description = "Xatolarni yuborish manzili. Bo'sh bo'lsa Sentry butunlay o'chiq.",
            Kind = SettingValueKind.Secret,
            Source = SettingSource.Environment,
            ConfigurationKey = "Sentry:Dsn",
            ReadOnlyReason =
                "DSN xatolar oqimini TASHQI xizmatga yo'naltiradi. Bazadan boshqarilsa, "
                + "panelga kirgan odam butun xato oqimini (ichida so'rov konteksti bilan) "
                + "o'z serveriga burib yubora olardi. " + StartupBoundReason,
        },

        // ================================================================ BALL TIZIMI
        //
        // Ikkalasini `PointsSyncJob` HAR YURISHDA o'qiydi (`ChatRetentionJob`
        // naqshi): panelda o'zgartirilgan qiymat keyingi yurishdayoq ishlaydi.

        new()
        {
            Key = "gamification.points_enabled",
            Group = SettingGroup.Gamification,
            DisplayName = "Ball tizimi",
            Description =
                "O'quvchilar darsga kelish, baho, vazifa, test va dars videosi uchun ball oladi; "
                + "darsga kelmaganda ball ayiriladi. O'quvchilar reytingi shu ball bo'yicha "
                + "tuziladi. O'chirilsa yangi ball yozilmaydi, eski ballar saqlanadi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            ConfigurationKey = "Gamification:PointsEnabled",
            DefaultValue = "true",
        },

        new()
        {
            Key = "gamification.lesson_message_enabled",
            Group = SettingGroup.Gamification,
            DisplayName = "Darsdan keyin ball haqida Telegram xabari",
            Description =
                "Dars yakunlanib davomat yozilgach o'quvchiga Telegram orqali qisqa xabar boradi: "
                + "nechta ball oldi, shu oydagi jami va guruhdagi o'rni. 22:00 dan 08:00 gacha "
                + "xabarlar ertalabga qoldiriladi. Faqat oxirgi 24 soatdagi darslar uchun.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            ConfigurationKey = "Gamification:LessonMessageEnabled",

            // ★ STANDART — O'CHIQ: yangi versiya chiqqan kuni hamma o'quvchiga
            // kutilmagan xabar ketmasin. Administrator matnni ko'rib, o'zi yoqadi.
            DefaultValue = "false",
        },

        new()
        {
            Key = "gamification.streak_reminder_enabled",
            Group = SettingGroup.Gamification,
            DisplayName = "Kunlik seriya eslatmasi (Mustaqil)",
            Description =
                "Mustaqil o'quvchi ketma-ket kamida 2 kun o'qigan bo'lsa-yu, bugun hali o'qimagan bo'lsa, "
                + "kechqurun (19:00–22:00) Telegram orqali bitta eslatma boradi: «seriyangiz kuymasin». "
                + "Kuniga ko'pi bilan bitta.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            ConfigurationKey = "Gamification:StreakReminderEnabled",

            // ★ STANDART — YOQIQ (2026-11-21, loyiha egasi seriya eslatmasini so'radi);
            // faqat Mustaqil o'quvchilarga va faqat seriya bor bo'lsa ketadi.
            DefaultValue = "true",
        },

        // ================================================================ DARS ESLATMALARI (2026-12-26)
        //
        // Ikkalasini `LessonReminderJob` HAR YURISHDA o'qiydi — paneldan
        // o'zgartirilgan qiymat bir daqiqa ichida ishlaydi.

        new()
        {
            Key = "lessons.reminders_enabled",
            Group = SettingGroup.Gamification,
            DisplayName = "Dars eslatmalari (guruh o'quvchilariga)",
            Description =
                "Dars kuni ertalab 09:00 da va darsdan 30 daqiqa oldin Telegram orqali eslatma boradi. "
                + "Bekor qilingan darsga eslatma ketmaydi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,

            // ★ STANDART — YOQIQ: loyiha egasi aynan shuni so'radi (2026-12-26).
            DefaultValue = "true",
        },

        new()
        {
            Key = "lessons.reminders_all_groups",
            Group = SettingGroup.Gamification,
            DisplayName = "Dars eslatmalari hamma guruhga yuborilsin",
            Description =
                "O'chiq bo'lsa, eslatma faqat oxirgi 14 kunda platformada kamida bitta darsi boshlangan "
                + "guruhlarga boradi. Yoqilsa — jadvalida darsi bor HAMMA guruhga, darsini platformada "
                + "o'tmaydiganlarga ham.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            DefaultValue = "false",
        },

        // ================================================================ MUSTAQIL ESLATMALAR (2026-11-25)
        //
        // Ikkalasini `SelfStudyNudgeJob` HAR YURISHDA o'qiydi — paneldan
        // o'zgartirilgan qiymat keyingi yurishdayoq ishlaydi.

        new()
        {
            Key = "selfstudy.nudges_enabled",
            Group = SettingGroup.Gamification,
            DisplayName = "Mustaqil o'quvchilarga faolsizlik eslatmalari",
            Description =
                "Mustaqil o'quvchi darsga kirmay qo'ysa, Telegram orqali eslatma boradi: 1- va 2-kuni "
                + "yengil turtki, 3-kuni yordamchi ustozga «shaxsiy murojaat qiling» xabari, 5-kuni «nima "
                + "xalaqit beryapti?» savoli (tugmalar bilan), 14-kuni oxirgi xabar. O'quvchi dars "
                + "qilishi bilan zanjir to'xtaydi. Kuniga ko'pi bilan bitta xabar; o'quvchi "
                + "eslatmalarni o'zi o'chira oladi.",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,

            // ★ STANDART — O'CHIQ (ball xabari bilan AYNI sabab): yangi versiya
            // chiqqan kuni hamma o'quvchiga kutilmagan xabar ketmasin.
            // Administrator matnlarni ko'rib, o'zi yoqadi.
            DefaultValue = "false",
        },

        new()
        {
            Key = "selfstudy.nudge_hour",
            Group = SettingGroup.Gamification,
            DisplayName = "Eslatmalar yuboriladigan soat (Toshkent vaqti)",
            Description =
                "Eslatmalar shu soatdan boshlab 2 soat ichida yuboriladi. Standart — 19:00: "
                + "kun ishlari tugab, odam bo'shagan payt. Tunda (22:00 dan keyin) xabar ketmasligi "
                + "uchun eng kechi — 20.",
            Kind = SettingValueKind.Number,
            Source = SettingSource.Database,
            DefaultValue = "19",
            Minimum = 8m,
            Maximum = 20m,
        },

        // ================================================================ ONLAYN SOTUV
        //
        // Hammasini `ShopService` va bot HAR CHAQIRUVDA o'qiydi — paneldan
        // o'zgartirilgan qiymat darhol ishlaydi.

        new()
        {
            Key = "sales.self_signup_enabled",
            Group = SettingGroup.Sales,
            DisplayName = "Saytda o'zi ro'yxatdan o'tish",
            Description =
                "Yoqilsa, bazada yo'q raqam bilan botga kelgan odamga o'quvchi profili OCHILADI "
                + "(guruhsiz va obunasiz). U faqat tariflar va o'z profilini ko'radi — darslar "
                + "to'lov tasdiqlangandan keyin ochiladi. O'chiq bo'lsa, profilni faqat o'quv "
                + "bo'limi ochadi (avvalgi tartib).",
            Kind = SettingValueKind.Toggle,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:SelfSignupEnabled",

            // ★ STANDART — O'CHIQ: yopiq tizimni ochish — ongli qaror bo'lsin.
            DefaultValue = "false",
        },

        new()
        {
            Key = "sales.staff_chat_id",
            Group = SettingGroup.Sales,
            DisplayName = "Buyurtmalar uchun Telegram guruh ID'si",
            Description =
                "Yangi buyurtma shu guruhga «Tasdiqlash / Rad etish» tugmalari bilan keladi. "
                + "Botni guruhga qo'shing va guruh ID'sini yozing (masalan -1001234567890). "
                + "Tugmani faqat botga ulangan administrator yoki o'quv bo'limi xodimi bosa oladi. "
                + "Bo'sh bo'lsa buyurtmalar faqat paneldagi «Buyurtmalar» sahifasida ko'rinadi.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:StaffChatId",
            MaxLength = 32,
        },

        new()
        {
            Key = "sales.payment_instructions",
            Group = SettingGroup.Sales,
            DisplayName = "To'lov yo'riqnomasi",
            Description =
                "Buyurtma berilgach o'quvchiga ko'rsatiladigan matn: qayerga va qanday to'lash kerak.",
            Kind = SettingValueKind.Text,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:PaymentInstructions",
            DefaultValue =
                "Payme yoki Click ilovasida ZIN-NUR kassasiga ko'rsatilgan summani to'lang va "
                + "izohga buyurtma kodini yozing. To'lov tekshirilgach darslar ochiladi.",
        },

        new()
        {
            Key = "sales.payme_url",
            Group = SettingGroup.Sales,
            DisplayName = "Payme to'lov havolasi",
            Description = "Kassangizning Payme havolasi. Bo'sh bo'lsa tugma ko'rinmaydi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:PaymeUrl",
        },

        new()
        {
            Key = "sales.click_url",
            Group = SettingGroup.Sales,
            DisplayName = "Click to'lov havolasi",
            Description = "Kassangizning Click havolasi. Bo'sh bo'lsa tugma ko'rinmaydi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:ClickUrl",
        },

        // ★ RAHMAT (2026-10-31, loyiha egasi): Milliy o'quvchisi profilidagi
        //   «To'lash» tugmasi shu havolaga olib boradi. Standart qiymat — markaz
        //   kassasining hozirgi havolasi; almashsa, shu yerdan o'zgartiriladi.
        new()
        {
            Key = "sales.rahmat_url",
            Group = SettingGroup.Sales,
            DisplayName = "Rahmat to'lov havolasi",
            Description = "Milliy o'quvchilari profildagi «To'lash» orqali shu havolada to'laydi. Bo'sh bo'lsa tugma ko'rinmaydi.",
            Kind = SettingValueKind.Text,
            Format = SettingFormat.Url,
            Source = SettingSource.Database,
            ConfigurationKey = "Sales:RahmatUrl",
            DefaultValue = "https://l.rhmt.uz/cRxlRe",
        },
    ];

    /// <summary>
    /// ════════════════════════════════════════════════════════════════
    /// 🔴 "BREAK-GLASS" MUHIT O'ZGARUVCHILARI — TIZIMNI QAYTA OCHISH KALITI
    /// ════════════════════════════════════════════════════════════════
    ///
    /// Bu ikki kalit BAZADAGI qiymatdan USTUN turadi (registrning odatiy
    /// qoidasidan yagona istisno).
    ///
    /// ★ NIMA UCHUN AYNAN SHU IKKITASI VA BOSHQA HECH BIRI:
    ///
    /// 2026-08-13 dan boshlab tizimga kirishning HAR IKKALA yo'li ham
    /// Telegram botiga tayanadi (email va parol olib tashlandi). Bot
    /// tokeni esa bazada. Ya'ni bu ikki qiymat platformadagi YAGONA
    /// sozlama bo'lib qoldi, uni buzish "hech kim, hech qachon kira
    /// olmaydi" holatiga olib keladi — VA uni tuzatadigan panel ham
    /// o'sha kirish ortida qoladi.
    ///
    /// Boshqa kalitlar bunday emas: buzuq ombor manzili faqat fayllarni,
    /// buzuq LiveKit kaliti faqat jonli darsni to'xtatadi — tizimga
    /// kirib, ularni paneldan tuzatish mumkin qoladi.
    ///
    /// ⚠️ QO'YILGAN BO'LSA — DOIM ISHLAYDI, "faqat avariyada" degan
    ///    texnik cheklov YO'Q. Shuning uchun uni tiklashdan KEYIN
    ///    olib tashlash kerak, aks holda tokenni paneldan almashtirish
    ///    imkoniyati mangu yopiq qoladi. Panel buni ochiq ko'rsatadi:
    ///    maydon qulflanadi va <see cref="Reason"/> matni chiqadi.
    ///
    /// Amaliy tartib: <c>docs/DEPLOY_UBUNTU.md</c>.
    /// </summary>
    public static class TelegramOverrideKeys
    {
        /// <summary>
        /// Konfiguratsiya yo'li. Muhit o'zgaruvchisi ko'rinishi:
        /// <c>Telegram__BotTokenOverride</c> (ASP.NET Core ikki pastki
        /// chiziqni <c>:</c> deb o'qiydi).
        ///
        /// ★ NIMA UCHUN <c>Telegram:BotToken</c> NING O'ZI EMAS: u
        /// allaqachon "baza bo'sh bo'lgandagi BOSHLANG'ICH qiymat"
        /// ma'nosini bildiradi va deploy fayllarida shu ma'noda turibdi.
        /// Ayni kalitga ikkinchi, teskari ma'no berilsa, mavjud
        /// o'rnatishlarda bazadagi token JIMGINA e'tiborsiz qolardi —
        /// ya'ni tuzatish vositasi o'zi buzuvchiga aylanardi.
        /// </summary>
        public const string BotToken = "Telegram:BotTokenOverride";

        /// <summary>Muhit o'zgaruvchisi: <c>Telegram__WebhookSecretOverride</c>.</summary>
        public const string WebhookSecret = "Telegram:WebhookSecretOverride";

        /// <summary>Panelda ko'rinadigan matn (ikkala kalit uchun AYNI).</summary>
        public const string Reason =
            "Bu qiymat hozir MUHIT O'ZGARUVCHISI bilan ustidan yozilgan va u bazadagi "
            + "qiymatdan ustun turibdi. Bu — tizimni qayta ochish uchun qo'yiladigan "
            + "shoshilinch kalit (`Telegram__BotTokenOverride` / "
            + "`Telegram__WebhookSecretOverride`). Paneldan o'zgartirish hech qanday "
            + "ta'sir qilmaydi. Qayta paneldan boshqarish uchun o'zgaruvchini serverdan "
            + "olib tashlab, API'ni qayta ishga tushiring.";
    }

    /// <summary>
    /// Moliya kalitlarining ESKI TIZIMDAGI nomlari. Ular <c>const</c> —
    /// ko'chirish skripti va <c>FinanceSettingsStore</c> AYNI satrga tayanadi.
    /// </summary>
    public static class FinanceKeys
    {
        public const string Threshold = "payment_block_threshold";
        public const string Scope = "payment_block_scope";
    }

    /// <summary>
    /// <c>livekit.provider</c> tanlovlari. <c>const</c> — registr,
    /// <c>SettingCoupling</c> va <c>RuntimeLiveKitOptions</c> AYNI satrga
    /// tayanadi.
    /// </summary>
    public static class LiveKitProviders
    {
        public const string SelfHosted = "SelfHosted";
        public const string Cloud = "Cloud";
    }

    /// <summary>Registrdagi ommaviy kalitlar (kod ichidan murojaat uchun).</summary>
    public static class Keys
    {
        public const string SupportContact = "general.support_contact";

        public const string BlockThreshold = "finance.block_threshold";
        public const string BlockScope = "finance.block_scope";
        public const string EnforceBlock = "finance.enforce_block";

        public const string TelegramBotToken = "telegram.bot_token";
        public const string TelegramWebhookSecret = "telegram.webhook_secret";
        public const string TelegramMiniAppUrl = "telegram.mini_app_url";
        public const string TelegramBotUsername = "telegram.bot_username";

        // 2026-08-14 da paneldan boshqariladigan bo'ldi (sabab registrda).
        public const string LiveKitUrl = "livekit.url";

        public const string LiveKitApiKey = "livekit.api_key";
        public const string LiveKitApiSecret = "livekit.api_secret";

        // 2026-09-21: LiveKit Cloud — zaxira yo'l (sabab registrda).
        public const string LiveKitProvider = "livekit.provider";

        /// <summary>Dars tugaganda LiveKit xonasini (va ichki guruhlarni) yopish (2026-10-31).</summary>
        public const string LiveKitCloseRoomOnEnd = "livekit.close_room_on_end";
        public const string LiveKitCloudUrl = "livekit.cloud_url";
        public const string LiveKitCloudApiKey = "livekit.cloud_api_key";
        public const string LiveKitCloudApiSecret = "livekit.cloud_api_secret";

        public const string StorageServiceUrl = "storage.service_url";

        // 2026-08-13 da paneldan boshqariladigan bo'ldi (sabab registrda).
        public const string StoragePublicUrl = "storage.public_url";

        public const string StorageBucket = "storage.bucket";
        public const string StorageAccessKey = "storage.access_key";
        public const string StorageSecretKey = "storage.secret_key";
        public const string StorageRegion = "storage.region";

        // ---------------------------------------------------------------- WAVE 1
        public const string LessonVideoMaxMb = "lesson.video_max_mb";
        public const string LessonImageMaxMb = "lesson.image_max_mb";

        // ---------------------------------------------------------------- WAVE 3: chat retention
        //
        // Ikkalasini ham FAQAT `ChatRetentionJob` o'qiydi va u ularni HAR
        // YURISHDA qaytadan o'qiydi — ishga tushishda emas. Sabab
        // `JobsSetup` dagi izohda: aks holda panel vazifa umuman qaramaydigan
        // qiymatni tahrirlardi.
        public const string ChatRetentionEnabled = "chat.retention_enabled";
        public const string ChatRetentionMonths = "chat.retention_months";
        public const string ChatVoicePerDay = "chat.voice_per_day";
        public const string CommunityEnabled = "community.enabled";
        public const string ChatVoiceMaxSeconds = "chat.voice_max_seconds";

        // ---------------------------------------------------------------- ball tizimi
        public const string PointsEnabled = "gamification.points_enabled";
        public const string PointsLessonMessageEnabled = "gamification.lesson_message_enabled";
        public const string StreakReminderEnabled = "gamification.streak_reminder_enabled";

        // ---------------------------------------------------------------- dars eslatmalari
        public const string LessonRemindersEnabled = "lessons.reminders_enabled";
        public const string LessonRemindersAllGroups = "lessons.reminders_all_groups";

        // ---------------------------------------------------------------- mustaqil eslatmalar
        public const string SelfStudyNudgesEnabled = "selfstudy.nudges_enabled";
        public const string SelfStudyNudgeHour = "selfstudy.nudge_hour";

        // ---------------------------------------------------------------- onlayn sotuv
        public const string SalesSelfSignupEnabled = "sales.self_signup_enabled";
        public const string SalesStaffChatId = "sales.staff_chat_id";
        public const string SalesPaymentInstructions = "sales.payment_instructions";
        public const string SalesPaymeUrl = "sales.payme_url";
        public const string SalesClickUrl = "sales.click_url";
        public const string SalesRahmatUrl = "sales.rahmat_url";

        // ---------------------------------------------------------------- R5: yozuv ko'rinishi
        //
        // ★ NIMA UCHUN MIGRATSIYASIZ KALIT, YANGI USTUN EMAS: "butun bo'lim
        //   yopilsin" (talabdagi *"entire part of records"*) — markaz
        //   darajasidagi qaror va u yagona qiymat. Uni saqlash uchun jadval
        //   ham, migratsiya ham kerak emas; buning ustiga admin panelida u
        //   BIR SATR frontend kodisiz paydo bo'ladi (registr o'zi forma
        //   quradi).
        //
        // ⚠️ HAR SO'ROVDA O'QILADI (`ISettingsResolver` keshi orqali), ishga
        //   tushishda emas — ya'ni paneldan o'zgartirilsa DARHOL kuchga
        //   kiradi. Aks holda "saqlandi" deyilib, o'quvchilarda hech nima
        //   o'zgarmasdi.
        public const string RecordingsVisibleToStudents = "recordings.visible_to_students";

        // ---------------------------------------------------------------- YOZUV QUVURI v2 (SPEC-RECORDING-V2 §2.7)
        //
        // ★ NIMA UCHUN HAMMASI SHU YERDA, GARCHI ULARNI TURLI QATLAMLAR
        //   O'QISA HAM: registrga kalit qo'shish — bitta joyda bo'lishi
        //   SHART bo'lgan amal (takroriy `Key` ilovani ISHGA TUSHISHDA
        //   yiqitadi, sabab sinf izohida). Konstantalar ham shu yerda
        //   tursa, "bu kalitni kim o'qiydi?" savoliga javob bitta
        //   qidiruv bilan topiladi.
        //
        // ⚠️ HAR YURISHDA QAYTA O'QILADI (`ISettingsResolver` keshi
        //   orqali), ishga tushishda emas — yoyish rejasining butun
        //   ma'nosi shunda: kalit paneldan yoqiladi va KEYINGI dars
        //   allaqachon yangi usulda yoziladi.

        /// <summary>Favqulodda tormoz — o'chiq bo'lsa yangi usul UMUMAN ishlamaydi.</summary>
        public const string RecordingsTrackPipelineEnabled = "recordings.track_pipeline_enabled";

        /// <summary>Ikkala usulda yoziladigan guruhlar (vergul bilan) — A/B solishtiruv.</summary>
        public const string RecordingsTrackPipelineShadowGroups =
            "recordings.track_pipeline_shadow_groups";

        public const string RecordingsComposeWindowStart = "recordings.compose_window_start";
        public const string RecordingsComposeWindowEnd = "recordings.compose_window_end";
        public const string RecordingsComposePreset = "recordings.compose_preset";
        public const string RecordingsComposeCrf = "recordings.compose_crf";

        // ★ 2026-10-31: montaj chiqishi (standart 720p / 15 fps / 64k mono).
        public const string RecordingsComposeResolution = "recordings.compose_resolution";
        public const string RecordingsComposeFps = "recordings.compose_fps";
        public const string RecordingsComposeAudioBitrateKbps = "recordings.compose_audio_bitrate_kbps";
        public const string RecordingsComposeAudioChannels = "recordings.compose_audio_channels";

        /// <summary>Xona ovozi (o'quvchilar bilan) yoki faqat ustoz treki.</summary>
        public const string RecordingsAudioCaptureMode = "recordings.audio_capture_mode";

        public const string RecordingsComposeAudioOffsetMs = "recordings.compose_audio_offset_ms";

        // ---------------------------------------------------------------- yozuv saqlash muddati (2026-10-31)

        /// <summary>Shu kundan eski yozuvlar DOIMIY o'chiriladi (<c>RecordingRetentionJob</c>).</summary>
        public const string RecordingsRetentionDays = "recordings.retention_days";
    }

    /// <summary>
    /// ISH JARAYONIDA o'qiladigan kalitlar — ya'ni <see cref="SettingSource.Database"/>
    /// manbali hammasi.
    ///
    /// ★ NIMA UCHUN ALOHIDA RO'YXAT: keshni to'ldiruvchi
    /// (<c>IRuntimeSettings</c>) AYNAN shu ro'yxatni o'qiydi. "Faqat muhit"
    /// kalitlari keshga UMUMAN tushmaydi — ular baribir o'zgarmaydi, va JWT
    /// kaliti kabi sirlarni butun ilova umri davomida yashaydigan singleton
    /// lug'atda ushlab turishning hech qanday foydasi yo'q, faqat ortiqcha
    /// oshkorlik bo'lardi.
    /// </summary>
    public static IReadOnlyList<SettingDefinition> Runtime { get; } =
        All.Where(d => d.Source == SettingSource.Database).ToArray();

    /// <summary>
    /// Registr o'zi izchilmi. Bu tekshiruv TESTDA chaqiriladi, ish paytida
    /// emas: xato registr — dasturchi xatosi, foydalanuvchi xatosi emas,
    /// shuning uchun uni ishga tushirishda emas, CI'da ushlash kerak.
    /// </summary>
    public static IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        var storageKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var definition in All)
        {
            if (!IsWellFormedKey(definition.Key))
                problems.Add($"'{definition.Key}': kalit faqat a-z, 0-9, '.' va '_' dan iborat bo'lsin.");

            if (!storageKeys.Add(definition.StorageKey))
                problems.Add($"'{definition.Key}': '{definition.StorageKey}' saqlash kaliti takrorlangan.");

            // AppSettings.Key ustuni 100 belgi — undan uzun kalit bazaga sig'maydi.
            if (definition.StorageKey.Length > StorageKeyMaxLength)
                problems.Add($"'{definition.Key}': saqlash kaliti {StorageKeyMaxLength} belgidan uzun.");

            if (definition.Kind == SettingValueKind.Choice && definition.Choices.Count == 0)
                problems.Add($"'{definition.Key}': tanlov turi uchun ro'yxat bo'sh.");

            // Faqat o'qish uchun sabab MAJBURIY — aks holda panelda o'chirilgan
            // maydon izohsiz turardi va foydalanuvchi buni xato deb o'ylardi.
            if (!definition.IsEditable && string.IsNullOrWhiteSpace(definition.ReadOnlyReason))
                problems.Add($"'{definition.Key}': faqat o'qish uchun, lekin sababi yozilmagan.");

            if (definition.Source == SettingSource.Environment
                && string.IsNullOrWhiteSpace(definition.ConfigurationKey))
            {
                problems.Add($"'{definition.Key}': muhit sozlamasi, lekin konfiguratsiya kaliti yo'q.");
            }

            // ── "BREAK-GLASS" KALITINING IZCHILLIGI ────────────────────
            //
            // ★ SABAB MAJBURIY: ustidan yozish kuchga kirganda panel
            //   maydonni QULFLAYDI. Sababsiz qulflangan maydon
            //   administratorni "nega ishlamayapti?" degan savol bilan
            //   yolg'iz qoldirardi — bu registrda `ReadOnlyReason` uchun
            //   allaqachon qabul qilingan qoidaning aynan o'zi.
            if (definition.OverrideConfigurationKey is { Length: > 0 }
                && string.IsNullOrWhiteSpace(definition.OverrideReason))
            {
                problems.Add($"'{definition.Key}': ustidan yozish kaliti bor, lekin sababi yozilmagan.");
            }

            // ★ FAQAT `Database` KALITLARIDA MA'NOGA EGA: `Environment`
            //   kalitlari uchun baza baribir o'qilmaydi, ya'ni "ustidan
            //   yozish" degan tushuncha u yerda bo'sh so'z bo'lardi va
            //   uni ko'rgan odam registrni noto'g'ri tushunardi.
            if (definition.OverrideConfigurationKey is { Length: > 0 }
                && definition.Source != SettingSource.Database)
            {
                problems.Add($"'{definition.Key}': ustidan yozish faqat `Database` manbali kalit uchun.");
            }

            // Standart qiymatning o'zi tekshiruvdan o'tishi shart — aks holda
            // "standartga qaytarish" tugmasi 400 xato beradigan holatga tushardi.
            if (definition.DefaultValue.Length > 0
                && !SettingValueParser.TryNormalize(definition, definition.DefaultValue, out _, out var error))
            {
                problems.Add($"'{definition.Key}': standart qiymat o'z qoidasidan o'tmadi ({error}).");
            }

            if (definition.MinLength > definition.MaxLength)
                problems.Add($"'{definition.Key}': eng qisqa uzunlik eng uzunidan katta.");
        }

        // Bog'langan to'plamlar registrga MOS bo'lishi shart: nomi xato
        // yozilgan kalit jimgina e'tiborsiz qolardi va "TO'LIQ yoki BO'SH"
        // himoyasi o'sha to'plam uchun UMUMAN ishlamasdi.
        foreach (var rule in SettingCoupling.Rules)
        {
            foreach (var key in rule.Keys)
            {
                if (!Index.TryGetValue(key, out var member))
                {
                    problems.Add($"'{rule.Name}' to'plamida registrda yo'q kalit: '{key}'.");
                    continue;
                }

                if (!member.IsEditable)
                    problems.Add($"'{key}': bog'langan to'plam a'zosi, lekin tahrirlanmaydi.");
            }
        }

        // Faollashtirish qoidasining tanlov kaliti — tahrirlanadigan
        // tanlov va faol qiymat uning ro'yxatida bo'lishi SHART. Aks holda
        // qoida hech qachon ishga tushmasdi va himoya jimgina yo'qolardi.
        foreach (var activation in SettingCoupling.Activations)
        {
            if (!Index.TryGetValue(activation.SelectorKey, out var selector))
            {
                problems.Add($"Faollashtirish qoidasida registrda yo'q kalit: '{activation.SelectorKey}'.");
                continue;
            }

            if (selector.Kind != SettingValueKind.Choice || !selector.IsEditable)
                problems.Add($"'{selector.Key}': faollashtirish tanlovi tahrirlanadigan Choice bo'lsin.");

            if (!selector.Choices.Contains(activation.ActiveValue, StringComparer.Ordinal))
                problems.Add($"'{selector.Key}': '{activation.ActiveValue}' tanlovlar ro'yxatida yo'q.");

            if (!SettingCoupling.Rules.Contains(activation.Set))
                problems.Add($"'{selector.Key}': faollashtirish to'plami `SettingCoupling.Rules` da yo'q.");
        }

        return problems;
    }

    private const int StorageKeyMaxLength = 100;

    private static bool IsWellFormedKey(string key)
    {
        if (key.Length == 0)
            return false;

        foreach (var symbol in key)
        {
            var ok = (symbol >= 'a' && symbol <= 'z')
                     || (symbol >= '0' && symbol <= '9')
                     || symbol == '.'
                     || symbol == '_';

            if (!ok)
                return false;
        }

        return true;
    }

    /// <summary>Guruhlarni e'lon tartibida qaytaradi (panel shu tartibda chizadi).</summary>
    public static IReadOnlyList<SettingGroup> Groups { get; } =
        All.Select(d => d.Group).Distinct().ToArray();

    /// <summary>Diagnostika uchun qisqa tavsif.</summary>
    public static string Describe() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"SettingsRegistry: {All.Count} sozlama, {Groups.Count} guruh.");
}
