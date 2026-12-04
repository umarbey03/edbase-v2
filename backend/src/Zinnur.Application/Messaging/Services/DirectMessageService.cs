using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zinnur.Application.Common.Exceptions;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Application.Courses;
using Zinnur.Application.Courses.Services;
using Zinnur.Application.Gating.Services;
using Zinnur.Application.Media;
using Zinnur.Application.Messaging.Dtos;
using Zinnur.Application.Notifications;
using Zinnur.Application.Notifications.Dtos;
using Zinnur.Application.Notifications.Services;
using Zinnur.Application.Scheduling.Services;
using Zinnur.Application.Settings;
using Zinnur.Application.Settings.Services;
using Zinnur.Application.Telegram;
using Zinnur.Domain.Entities;
using Zinnur.Domain.Enums;

namespace Zinnur.Application.Messaging.Services;

/// <summary>
/// ========================================================================
/// KURATOR YOZISHMASI — USE-CASE QATLAMI
/// ========================================================================
///
/// Uchta ish bor: (1) suhbatdoshni ANIQLASH va ruxsatni tekshirish,
/// (2) ma'lumotni N+1 siz o'qish, (3) Domain qoidasini chaqirish.
/// Xabarni yaratish va o'qilgan deb belgilash qoidasi
/// <see cref="DirectMessage"/> ichida.
///
/// ── QARZDORLIK DARVOZASI ATAYLAB QO'YILMADI ────────────────────────────
///
/// Eski tizim <c>curator-chat</c> ni ham <c>ensure_not_blocked</c> bilan
/// yopardi. v2 da bu QAYTARILMADI: kurator chati — o'quvchining markaz
/// bilan YAGONA yozma aloqa kanali. Uni qarz uchun yopish "to'lov haqida
/// gaplashish uchun avval to'lang" degan yopiq halqa hosil qiladi va
/// qarzni undirishni QIYINLASHTIRADI. Video darslar va jonli darsga
/// kirish esa avvalgidek bloklanadi (<c>PaymentBlockScope</c>).
/// </summary>
public sealed class DirectMessageService(
    IApplicationDbContext db,
    ICuratorDirectory curators,
    // ===== R40 · «KETMA-KETLIK BO'YICHA» =====
    //
    // Gating savol YOZISHDA tekshiriladi: ochilmagan dars haqida savol
    // berish sur'at nazorati atrofidan aylanib o'tish yo'li bo'lardi
    // (batafsil — `SendAsync` ichida).
    IGatingService gating,
    // ===== 2026-08-17 · FAYL/RASM BILAN XABAR =====
    IMediaStorage storage,
    ISettingsResolver settings,
    ILogger<DirectMessageService> logger,
    // ===== 2026-11-18 · 24/7 CHAT: jonli yetkazish va Telegram turtkisi =====
    INotificationNotifier notifier,
    INotificationOutbox outbox,
    TimeProvider clock,
    IScheduleTimeZoneProvider timeZone) : IDirectMessageService
{
    /// <summary>
    /// Telegram turtkisi oralig'i: bir suhbatda ketma-ket yozilgan xabarlar
    /// uchun BITTA xabar. Har xabarga Telegram jiringlashi spam bo'lardi.
    /// </summary>
    private static readonly TimeSpan TelegramNudgeWindow = TimeSpan.FromMinutes(10);

    /// <summary>Suhbatlar ro'yxatidagi oxirgi xabar ko'chirmasining uzunligi.</summary>
    private const int PreviewLength = 120;

    private const int DefaultTake = 50;
    private const int MaxTake = 100;

    /// <summary>
    /// Ruxsat etilgan fayl turlari — <c>GroupChatService.AttachmentCategories</c>
    /// bilan AYNI (rasm, ovoz, hujjat; video YO'Q — sabab o'sha izohda).
    /// </summary>
    private const MediaCategories AttachmentCategories =
        MediaCategories.Image | MediaCategories.Audio | MediaCategories.Document;

    /// <summary>Ombordagi mantiqiy papka — operator uni PREFIKS bo'yicha taniydi.</summary>
    private const string AttachmentFolder = "direct-message";

    // ================================================================= suhbatlar

    public async Task<IReadOnlyList<ConversationDto>> ListConversationsAsync(
        long userId, CancellationToken ct = default)
    {
        var user = await LoadUserAsync(userId, ct);

        return user.Role == UserRole.Student
            ? await StudentConversationsAsync(user, ct)
            : await StaffConversationsAsync(user, ct);
    }

    /// <summary>
    /// O'quvchining suhbatlari.
    ///
    /// ════════════════════════════════════════════════════════════════════
    /// R40 — RO'YXAT ENDI BIR NECHTA QATOR BO'LISHI MUMKIN
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// Ilgari bu yerda ANIQ BITTA qator bo'lardi (kurator). Endi guruhning
    /// <c>QuestionResponderRole</c> sozlamasi <c>Both</c> bo'lsa ustoz ham
    /// qo'shiladi, ya'ni o'quvchida IKKI suhbat bo'ladi.
    ///
    /// ★ TARTIB SERVERDA HAL QILINADI (`ResolveRespondersAsync`) — asosiy
    /// suhbatdosh doim birinchi. Frontend ro'yxatni qayta saralamaydi:
    /// aks holda "kimga yozish kerak" degan qaror ikki joyda bo'lardi.
    ///
    /// ★ STANDART SOZLAMADA (`Assistant`) natija BUGUNGIDEK — bitta qator
    /// yoki bo'sh ro'yxat. Ya'ni migratsiyadan keyin o'quvchi ekranida
    /// hech narsa o'zgarmaydi.
    /// </summary>
    private async Task<IReadOnlyList<ConversationDto>> StudentConversationsAsync(
        User student, CancellationToken ct)
    {
        var responders = await curators.ResolveRespondersAsync(student.Id, ct);

        // Xodim biriktirilmagan — bo'sh ro'yxat, XATO EMAS. Frontend
        // "Sizga hali kurator biriktirilmagan" deb ko'rsatadi.
        if (responders.Count == 0) return [];

        var staffIds = responders.Select(u => u.Id).ToList();

        // ★ BITTA AGREGAT SO'ROV, suhbat boshiga bittadan EMAS: ikki
        // suhbatda ikki so'rov ko'p emas, lekin naqsh xodim tomonidagi
        // bilan bir xil qolsin — u yerda 200 ta suhbat bo'ladi.
        var stats = await db.DirectMessages.AsNoTracking()
            .Where(m => m.StudentId == student.Id && staffIds.Contains(m.StaffId))
            .GroupBy(m => m.StaffId)
            .Select(g => new ThreadStats(
                g.Key,
                g.Max(m => m.Id),
                g.Count(m => m.SenderId != student.Id && !m.ReadByStudent)))
            .ToListAsync(ct);

        var statsByPeer = stats.ToDictionary(s => s.PeerId);

        var last = await LoadLastMessagesAsync(stats.ConvertAll(s => s.LastMessageId), ct);

        return responders.Select(peer =>
        {
            var threadStats = statsByPeer.GetValueOrDefault(peer.Id);

            return BuildConversation(
                peerId: peer.Id,
                peerName: peer.FullName,
                peerRole: peer.Role,
                groupName: null,
                stats: threadStats,
                last: threadStats is null
                    ? null
                    : last.GetValueOrDefault(threadStats.LastMessageId),
                viewerId: student.Id);
        }).ToList();
    }

    private async Task<IReadOnlyList<ConversationDto>> StaffConversationsAsync(
        User staff, CancellationToken ct)
    {
        var studentIds = await curators.StudentIdsAsync(staff.Id, ct);

        if (studentIds.Count == 0) return [];

        // ★ N+1 YO'Q: oxirgi xabar va o'qilmaganlar soni BITTA agregat
        // so'rovda. Eski tizim BUTUN yozishmani xotiraga tortib
        // (`select DmMessage where staff_id = ...` — cheklovsiz!), keyin
        // Python siklida oxirgisini topardi. 200 o'quvchili kuratorda bu
        // o'n minglab qator degani edi.
        var stats = await db.DirectMessages.AsNoTracking()
            .Where(m => m.StaffId == staff.Id && studentIds.Contains(m.StudentId))
            .GroupBy(m => m.StudentId)
            .Select(g => new ThreadStats(
                g.Key,
                g.Max(m => m.Id),
                g.Count(m => m.SenderId != staff.Id && !m.ReadByStaff)))
            .ToListAsync(ct);

        var statsByPeer = stats.ToDictionary(s => s.PeerId);

        var last = await LoadLastMessagesAsync(
            stats.ConvertAll(s => s.LastMessageId), ct);

        var peers = await db.Users.AsNoTracking()
            .Where(u => studentIds.Contains(u.Id) && u.IsActive)
            .Select(u => new PeerRow(u.Id, u.FullName, u.Role))
            .ToListAsync(ct);

        var groupNames = await GroupNamesAsync(studentIds, ct);

        var conversations = peers.ConvertAll(peer =>
        {
            var threadStats = statsByPeer.GetValueOrDefault(peer.Id);

            return BuildConversation(
                peer.Id,
                peer.FullName,
                peer.Role,
                groupNames.GetValueOrDefault(peer.Id),
                threadStats,
                threadStats is null ? null : last.GetValueOrDefault(threadStats.LastMessageId),
                staff.Id);
        });

        // KURATOR ISH OQIMI TARTIBI (eski tizimdagi bilan bir xil niyat,
        // lekin soddaroq): avval o'qilmagan xabari borlar, keyin oxirgi
        // faollik bo'yicha yangi avval, oxirida — hali hech yozmaganlar.
        conversations.Sort(static (left, right) =>
        {
            var byUnread = right.UnreadCount.CompareTo(left.UnreadCount);
            if (byUnread != 0) return byUnread;

            var byRecency = Nullable.Compare(right.LastMessageAt, left.LastMessageAt);
            if (byRecency != 0) return byRecency;

            return string.CompareOrdinal(left.PeerName, right.PeerName);
        });

        return conversations;
    }

    // ================================================================= tarix

    public async Task<MessagePageDto> GetThreadAsync(
        long userId, long peerId, long? beforeId, int take, long? moduleLessonId = null,
        CancellationToken ct = default)
    {
        var pair = await ResolvePairAsync(userId, peerId, ct);

        take = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);

        var query = db.DirectMessages.AsNoTracking()
            .Include(m => m.Attachments)
            .Where(m => m.StudentId == pair.StudentId && m.StaffId == pair.StaffId);

        if (beforeId is { } cursor)
            query = query.Where(m => m.Id < cursor);

        // Dars Dashboard'idagi mini-chat: faqat SHU darsdan yozilgan
        // xabarlar (`askAboutLesson` bilan yozilgan teg bilan AYNI maydon).
        if (moduleLessonId is { } lessonId)
            query = query.Where(m => m.ModuleLessonId == lessonId);

        // `take + 1` — "yana bormi?" savoliga qo'shimcha COUNT so'rovisiz
        // javob berish uchun klassik usul.
        var rows = await query
            .OrderByDescending(m => m.Id)
            .Take(take + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > take;
        if (hasMore) rows.RemoveAt(rows.Count - 1);

        rows.Reverse();     // eskidan yangiga — ekranga shundayligicha chiziladi

        var lessonNames = await LessonNamesAsync(rows, ct);

        var unread = await UnreadCountAsync(pair, ct);

        var items = rows.ConvertAll(m => Map(m, userId, pair, lessonNames));

        return new MessagePageDto(
            peerId,
            pair.PeerName,
            items,
            hasMore,
            hasMore && rows.Count > 0 ? rows[0].Id : null,
            unread);
    }

    // ================================================================= yuborish

    public async Task<DirectMessageDto> SendAsync(
        long userId, long peerId, SendDirectMessageRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pair = await ResolvePairAsync(userId, peerId, ct);

        // Kontekst darsi HAQIQATAN mavjudligini tekshiramiz. Aks holda
        // yaroqsiz Id to'g'ridan-to'g'ri tashqi kalit xatosiga (500) olib
        // borardi — foydalanuvchiga tushunarsiz "ichki server xatosi".
        if (request.ModuleLessonId is { } lessonId)
        {
            var exists = await db.ModuleLessons.AsNoTracking().AnyAsync(l => l.Id == lessonId, ct);

            if (!exists)
                throw Invalid(nameof(request.ModuleLessonId), "Bunday dars topilmadi.");

            // ═══════════════════════════════════════════════════════════
            // R40 — «KETMA-KETLIK BO'YICHA BO'LSIN»
            //
            // Loyiha egasining talabidagi shu ibora savolning O'ZIGA ham
            // tegishli: o'quvchi HALI OCHILMAGAN dars haqida savol bera
            // olmasligi kerak. Aks holda sur'at nazorati (gating) atrofidan
            // aylanib o'tish yo'li ochilardi — dars matni va topshiriqlari
            // savol-javob orqali oldindan oshkor bo'lardi.
            //
            // ★ FAQAT O'QUVCHIGA: xodim javob yozayotganda AYNI kontekstni
            //   qaytaradi va uning uchun gating umuman qo'llanmaydi
            //   (`GetLessonGateAsync` o'quvchi bo'yicha ishlaydi).
            //
            // ⚠️ ARZON YO'L: `GetLessonGateAsync` butun daraxtni qurmaydi
            //   va so'rov davomida keshlanadi.
            // ═══════════════════════════════════════════════════════════
            if (pair.ViewerIsStudent)
                await gating.EnsureLessonUnlockedAsync(pair.StudentId, lessonId, ct);
        }

        // Domain qoidasi: matn tozalanadi, bo'sh rad etiladi, o'qilgan
        // bayroqlari yuboruvchiga qarab qo'yiladi.
        var message = DirectMessage.Create(
            pair.StudentId,
            pair.StaffId,
            userId,
            request.ModuleLessonId,
            request.Body,
            clock.GetUtcNow());

        db.DirectMessages.Add(message);
        await db.SaveChangesAsync(ct);

        await AfterSentAsync(message, pair, ct);

        var lessonNames = await LessonNamesAsync([message], ct);

        return Map(message, userId, pair, lessonNames);
    }

    // ================================================================= biriktirmali xabar

    /// <inheritdoc />
    public async Task<DirectMessageDto> SendWithAttachmentsAsync(
        long userId,
        long peerId,
        SendDirectMessageAttachmentRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Files.Count == 0)
            throw Invalid("Fayl yuborilmadi.");

        if (request.Files.Count > DirectMessageAttachment.MaxPerMessage)
        {
            throw Invalid(
                "Bitta xabarga ko'pi bilan "
                + DirectMessageAttachment.MaxPerMessage.ToString(CultureInfo.InvariantCulture)
                + " ta fayl biriktiriladi.");
        }

        var pair = await ResolvePairAsync(userId, peerId, ct);

        // ★ GATING — `SendAsync` dagi AYNI qoida va AYNI sabab (fayl
        //   biriktirilgan savol ham "hali ochilmagan dars haqida savol"
        //   bo'lishi mumkin).
        if (request.ModuleLessonId is { } lessonId)
        {
            var exists = await db.ModuleLessons.AsNoTracking().AnyAsync(l => l.Id == lessonId, ct);

            if (!exists)
                throw Invalid("Bunday dars topilmadi.");

            if (pair.ViewerIsStudent)
                await gating.EnsureLessonUnlockedAsync(pair.StudentId, lessonId, ct);
        }

        if (!storage.IsConfigured)
        {
            throw new ServiceUnavailableException(
                "Fayl ombori (R2/S3) sozlanmagan — fayl qabul qilinmaydi. "
                + "Administrator uchun: `Storage:ServiceUrl`, `Storage:Bucket`, "
                + "`Storage:AccessKey`, `Storage:SecretKey` to'ldirilishi kerak.");
        }

        var limitBytes = await AttachmentLimitBytesAsync(ct);

        // HAMMA FAYL AVVAL TEKSHIRILADI, KEYIN BITTASI HAM YOZILADI —
        // sabab `GroupChatService.SendWithAttachmentsAsync` izohida.
        var prepared = new List<PreparedAttachment>(request.Files.Count);

        foreach (var file in request.Files)
        {
            if (file.Length <= 0)
                throw Invalid("Fayl bo'sh.");

            var signature = await DetectAttachmentAsync(file, ct);

            if (file.Length > limitBytes)
                throw AttachmentTooLarge(limitBytes);

            prepared.Add(new PreparedAttachment(file, signature));
        }

        if (pair.ViewerIsStudent && prepared.Any(p => p.Signature.Category == MediaCategories.Audio))
            await EnsureStudentVoiceAllowedAsync(userId, prepared, ct);

        var savedKeys = new List<string>(prepared.Count);

        try
        {
            var message = DirectMessage.CreateWithAttachments(
                pair.StudentId,
                pair.StaffId,
                userId,
                request.ModuleLessonId,
                request.Body,
                prepared.Count,
                clock.GetUtcNow());

            for (var index = 0; index < prepared.Count; index++)
            {
                var (file, signature) = prepared[index];

                file.Content.Position = 0;

                var objectKey = await storage.SaveAsync(
                    new MediaUpload(
                        AttachmentFolder, signature.Extension, signature.ContentType,
                        file.Content, file.Length),
                    ct);

                savedKeys.Add(objectKey);

                message.Attachments.Add(new DirectMessageAttachment
                {
                    Kind = ToAttachmentKind(signature.Category),
                    Position = index,
                    ObjectKey = objectKey,
                    ContentType = signature.ContentType,
                    FileName = GroupChatAttachment.SanitizeFileName(file.ClientFileName),
                    SizeBytes = file.Length,
                    DurationSec = file.DurationSec,
                    CreatedAt = message.SentAt,
                });
            }

            db.DirectMessages.Add(message);
            await db.SaveChangesAsync(ct);

            // Baza qabul qildi — kalitlar endi "yetim" emas.
            savedKeys.Clear();

            await AfterSentAsync(message, pair, ct);

            var lessonNames = await LessonNamesAsync([message], ct);

            return Map(message, userId, pair, lessonNames);
        }
        finally
        {
            // Faqat MUVAFFAQIYATSIZ yo'lda to'ladi (yuqorida `Clear`).
            foreach (var key in savedKeys)
                await TryDeleteFromStorageAsync(key, ct);
        }
    }

    /// <summary>
    /// ════════════════════════════════════════════════════════════════════
    /// XABAR SAQLANGACH (24/7 chat, 2026-11-18)
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// 1) JONLI: oluvchining ochiq oynasi darhol yangilanadi (SignalR).
    /// 2) TELEGRAM — HAR juftlikda (2026-11-18: kurator Milliy uchun ham 24/7
    ///    yordamchi, dars o'tmaydi): ilova
    ///    yopiq bo'lsa ham kurator savolni, o'quvchi esa javobni ko'radi.
    ///    Ketma-ket xabarlar uchun bitta turtki (<see cref="TelegramNudgeWindow"/>).
    ///
    /// ★ XABAR ALLAQACHON SAQLANGAN: bu yerdagi har qanday nosozlik
    ///   yuborishni yiqitmaydi — jurnalga yoziladi va o'tkazib yuboriladi.
    /// </summary>
    private async Task AfterSentAsync(DirectMessage message, ConversationPair pair, CancellationToken ct)
    {
        var recipientId = message.SentByStudent ? pair.StaffId : pair.StudentId;
        var senderId = message.SenderId;

        await notifier.DirectMessageReceivedAsync(recipientId, senderId, ct);

        try
        {
            var since = message.SentAt - TelegramNudgeWindow;
            var recentBurst = await db.DirectMessages.AsNoTracking()
                .AnyAsync(m => m.StudentId == pair.StudentId
                            && m.StaffId == pair.StaffId
                            && m.SenderId == senderId
                            && m.Id != message.Id
                            && m.SentAt >= since, ct);
            if (recentBurst) return;

            var recipient = await db.Users.AsNoTracking()
                .Where(u => u.Id == recipientId && u.IsActive)
                .Select(u => new { u.TelegramId })
                .FirstOrDefaultAsync(ct);
            if (recipient?.TelegramId is not { } chatId) return;

            var senderName = await db.Users.AsNoTracking()
                .Where(u => u.Id == senderId).Select(u => u.FullName).FirstOrDefaultAsync(ct);

            await outbox.EnqueueAsync(
                new NotificationRequest
                {
                    Channel = NotificationChannel.Telegram,
                    RecipientUserId = recipientId,
                    RecipientAddress = chatId.ToString(CultureInfo.InvariantCulture),
                    TemplateKey = TelegramTemplates.DirectMessageReceived,
                    Body = TelegramTemplates.DirectMessageText(
                        senderName, message.Body, message.Attachments.Count > 0, message.SentByStudent),
                    IdempotencyKey = string.Create(
                        CultureInfo.InvariantCulture, $"direct_message:{message.Id}"),
                },
                ct);
            await db.SaveChangesAsync(ct);
        }
#pragma warning disable CA1031 // Xabar saqlangan — turtki xatosi yuborishni yiqitmasin.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            DirectMessageAttachmentLog.NudgeFailed(logger, ex, message.Id);
        }
    }

    /// <inheritdoc />
    public async Task<LessonAssetDownload> OpenAttachmentAsync(
        long attachmentId, string? rangeHeader, long userId, CancellationToken ct = default)
    {
        var row = await db.DirectMessageAttachments.AsNoTracking()
            .Where(a => a.Id == attachmentId)
            .Select(a => new AttachmentRow(
                a.Id,
                a.Message!.StudentId,
                a.Message.StaffId,
                a.ObjectKey,
                a.ContentType,
                a.FileName,
                a.SizeBytes,
                a.Kind))
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(DirectMessageAttachment), attachmentId);

        // 🔴 RUXSAT — OMBORGA MUROJAATDAN OLDIN (sabab `GroupChatService`
        //   dagi AYNI izoh). `userId` ikkala tomon (o'quvchi/xodim) bo'lishi
        //   mumkin — `peerId` sifatida QARSHI tomon uzatiladi, shunda
        //   `ResolvePairAsync` AYNI (StudentId, StaffId) juftligini qaytaradi.
        var peerId = userId == row.StudentId ? row.StaffId : row.StudentId;
        await ResolvePairAsync(userId, peerId, ct);

        return await OpenStoredAttachmentAsync(row, rangeHeader, ct);
    }

    /// <inheritdoc />
    public async Task<OversightAttachment> OpenAttachmentForOversightAsync(
        long attachmentId, string? rangeHeader, CancellationToken ct = default)
    {
        var row = await LoadAttachmentRowAsync(attachmentId, ct);
        var download = await OpenStoredAttachmentAsync(row, rangeHeader, ct);
        return new OversightAttachment(row.StudentId, row.StaffId, download);
    }

    /// <inheritdoc />
    public async Task<(long StudentId, long StaffId)> GetAttachmentPairAsync(
        long attachmentId, CancellationToken ct = default)
    {
        var row = await LoadAttachmentRowAsync(attachmentId, ct);
        return (row.StudentId, row.StaffId);
    }

    /// <inheritdoc />
    public async Task<MessagePageDto> ReadThreadForOversightAsync(
        long studentId, long staffId, long? beforeId, int take, CancellationToken ct = default)
    {
        var names = await db.Users.AsNoTracking()
            .Where(u => u.Id == studentId || u.Id == staffId)
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        if (!names.TryGetValue(studentId, out var studentName))
            throw new NotFoundException(nameof(User), studentId);
        if (!names.TryGetValue(staffId, out var staffName))
            throw new NotFoundException(nameof(User), staffId);

        take = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);

        var query = db.DirectMessages.AsNoTracking()
            .Include(m => m.Attachments)
            .Where(m => m.StudentId == studentId && m.StaffId == staffId);

        if (beforeId is { } cursor)
            query = query.Where(m => m.Id < cursor);

        var rows = await query.OrderByDescending(m => m.Id).Take(take + 1).ToListAsync(ct);

        var hasMore = rows.Count > take;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        rows.Reverse();

        var lessonNames = await LessonNamesAsync(rows, ct);

        // ★ FAQAT O'QISH: "o'qildi" bayroqlariga TEGILMAYDI — nazoratchi
        //   ochgani kurator yoki o'quvchi uchun xabarni "ko'rilgan" qilib
        //   qo'ymasligi kerak. `Mine` doim false: ko'ruvchi suhbat a'zosi emas.
        var items = rows.ConvertAll(m => new DirectMessageDto(
            m.Id,
            m.SenderId,
            m.SenderId == studentId ? studentName : staffName,
            false,
            m.Body,
            m.ModuleLessonId,
            m.ModuleLessonId is { } id ? lessonNames.GetValueOrDefault(id) : null,
            m.SentAt,
            m.SenderId == studentId ? m.ReadByStaff : m.ReadByStudent,
            MapAttachments(m.Attachments)));

        var unreadByStaff = await db.DirectMessages.AsNoTracking()
            .CountAsync(m => m.StudentId == studentId && m.StaffId == staffId
                          && m.SenderId == studentId && !m.ReadByStaff, ct);

        return new MessagePageDto(
            studentId,
            string.Create(CultureInfo.InvariantCulture, $"{studentName} ↔ {staffName}"),
            items,
            hasMore,
            hasMore && rows.Count > 0 ? rows[0].Id : null,
            unreadByStaff);
    }

    private async Task<AttachmentRow> LoadAttachmentRowAsync(long attachmentId, CancellationToken ct) =>
        await db.DirectMessageAttachments.AsNoTracking()
            .Where(a => a.Id == attachmentId)
            .Select(a => new AttachmentRow(
                a.Id,
                a.Message!.StudentId,
                a.Message.StaffId,
                a.ObjectKey,
                a.ContentType,
                a.FileName,
                a.SizeBytes,
                a.Kind))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(DirectMessageAttachment), attachmentId);

    private async Task<LessonAssetDownload> OpenStoredAttachmentAsync(
        AttachmentRow row, string? rangeHeader, CancellationToken ct)
    {
        var attachmentId = row.Id;

        if (!storage.IsConfigured)
        {
            throw new ServiceUnavailableException(
                "Fayl ombori (R2/S3) sozlanmagan — faylni ochib bo'lmadi. "
                + "Administrator uchun: `Storage:ServiceUrl`, `Storage:Bucket`, "
                + "`Storage:AccessKey`, `Storage:SecretKey` to'ldirilishi kerak.");
        }

        var outcome = RangeHeader.TryParse(rangeHeader, row.SizeBytes, out var range);

        if (outcome == RangeParseOutcome.Unsatisfiable)
            throw new RangeNotSatisfiableException(row.SizeBytes);

        var requested = outcome == RangeParseOutcome.Satisfiable ? range : null;

        var stored = await storage.OpenReadAsync(row.ObjectKey, requested, ct)
            ?? throw new NotFoundException(nameof(DirectMessageAttachment), attachmentId);

        var contentType = string.IsNullOrWhiteSpace(row.ContentType)
            ? stored.ContentType
            : row.ContentType;

        return new LessonAssetDownload(
            stored,
            contentType,
            SuggestAttachmentFileName(row),
            stored.TotalLength ?? row.SizeBytes,
            stored.IsPartial ? requested : null);
    }

    // ---------------------------------------------------------------- biriktirma yordamchilari

    /// <summary>
    /// Fayl turini SEHRLI BAYTLARDAN aniqlaydi — `GroupChatService.DetectAttachmentAsync`
    /// bilan AYNI (kengaytma va klient `Content-Type` sarlavhasi HISOBGA OLINMAYDI).
    /// </summary>
    private static async Task<MediaSignature> DetectAttachmentAsync(
        LessonAssetUpload upload, CancellationToken ct)
    {
        var header = new byte[MediaSignatures.HeaderSize];

        upload.Content.Position = 0;

        var length = await upload.Content
            .ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct)
            .ConfigureAwait(false);

        if (length == 0)
            throw Invalid("Fayl bo'sh.");

        if (!MediaSignatures.TryDetect(
                header.AsSpan(0, length), AttachmentCategories, out var signature))
        {
            throw Invalid(
                "Faylning turi qo'llab-quvvatlanmaydi. Rasm (jpg, png, webp, gif, heic), "
                + "ovoz (mp3, m4a, ogg, webm, wav) yoki PDF yuboring. "
                + "⚠️ Fayl NOMI hisobga olinmaydi — tur fayl MAZMUNIDAN aniqlanadi.");
        }

        return signature;
    }

    /// <summary>
    /// ★ 24/7 YORDAMCHI LIMITI (2026-11-18): o'quvchi bir kunda
    /// <c>chat.voice_per_day</c> tadan ko'p ovozli xabar yubora olmaydi va
    /// har biri <c>chat.voice_max_seconds</c> dan uzun bo'lmaydi.
    ///
    /// ★ DAVOMIYLIK MIJOZDAN keladi (<c>durationSec</c>) — server ovozni
    ///   dekodlamaydi. Aldashning oldini olish uchun HAJM ham tekshiriladi:
    ///   ovoz yozuvchi ~32 kbit/s yozadi, shuning uchun soniyasiga
    ///   <see cref="MaxVoiceBytesPerSecond"/> dan katta fayl "aytilganidan
    ///   uzun" deb hisoblanadi.
    /// ★ KUN — Toshkent devor-vaqti bo'yicha, yarim tunda yangilanadi.
    /// </summary>
    private async Task EnsureStudentVoiceAllowedAsync(
        long studentId, List<PreparedAttachment> prepared, CancellationToken ct)
    {
        var maxSeconds = await ReadIntSettingAsync(VoiceMaxSecondsSetting, ct);
        foreach (var (file, signature) in prepared)
        {
            if (signature.Category != MediaCategories.Audio) continue;

            if (file.DurationSec is not { } seconds || seconds <= 0)
                throw Invalid("Ovozli xabarning davomiyligi aniqlanmadi — ovozni ilovada yozib yuboring.");

            if (seconds > maxSeconds + VoiceDurationToleranceSec
                || file.Length > (long)(maxSeconds + VoiceDurationToleranceSec) * MaxVoiceBytesPerSecond)
            {
                throw Invalid(string.Create(CultureInfo.InvariantCulture,
                    $"Ovozli xabar {maxSeconds} soniyadan oshmasin."));
            }
        }

        var perDay = await ReadIntSettingAsync(VoicePerDaySetting, ct);
        var sentToday = await VoiceSentTodayAsync(studentId, ct);

        if (sentToday >= perDay)
        {
            throw new ConflictException(string.Create(CultureInfo.InvariantCulture,
                $"Bugungi ovozli xabar limiti tugadi ({perDay} ta). Ertaga yana yubora olasiz — hozircha savolingizni matn yoki rasm bilan yozing."));
        }
    }

    public async Task<VoiceQuotaDto> GetVoiceQuotaAsync(long userId, CancellationToken ct = default)
    {
        var maxSeconds = await ReadIntSettingAsync(VoiceMaxSecondsSetting, ct);
        var user = await LoadUserAsync(userId, ct);
        if (user.Role != UserRole.Student)
            return new VoiceQuotaDto(null, 0, maxSeconds);

        var perDay = await ReadIntSettingAsync(VoicePerDaySetting, ct);
        return new VoiceQuotaDto(perDay, await VoiceSentTodayAsync(userId, ct), maxSeconds);
    }

    /// <summary>Bugun (Toshkent devor-vaqti, yarim tundan) yuborilgan ovozli xabarlar.</summary>
    private async Task<int> VoiceSentTodayAsync(long studentId, CancellationToken ct)
    {
        var localNow = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone.TimeZone);
        var dayStart = new DateTimeOffset(localNow.Date, localNow.Offset).ToUniversalTime();

        return await db.DirectMessages.AsNoTracking()
            .CountAsync(m => m.SenderId == studentId
                          && m.SentAt >= dayStart
                          && m.Attachments.Any(a => a.Kind == AttachmentKind.Audio), ct);
    }

    private async Task<int> ReadIntSettingAsync(SettingDefinition definition, CancellationToken ct)
    {
        var resolved = await settings.ResolveAsync(definition, ct);
        var value = SettingValueParser.TryReadDecimal(definition, resolved.Value, out var parsed)
            ? parsed
            : decimal.Parse(definition.DefaultValue, CultureInfo.InvariantCulture);
        return (int)value;
    }

    /// <summary>Yozuvchi tugmasi bosilishi va to'xtashi orasidagi kechikish uchun.</summary>
    private const int VoiceDurationToleranceSec = 2;

    /// <summary>~256 kbit/s — oddiy ovoz yozuvidan 8 baravar ko'p, shubhali fayl ushlanadi.</summary>
    private const int MaxVoiceBytesPerSecond = 32 * 1024;

    private static readonly SettingDefinition VoicePerDaySetting = Registered(SettingsRegistry.Keys.ChatVoicePerDay);
    private static readonly SettingDefinition VoiceMaxSecondsSetting = Registered(SettingsRegistry.Keys.ChatVoiceMaxSeconds);

    private static SettingDefinition Registered(string key) =>
        SettingsRegistry.TryGet(key, out var definition)
            ? definition
            : throw new InvalidOperationException($"Registrda '{key}' sozlamasi yo'q.");

    /// <summary>Hajm chegarasi — `lesson.image_max_mb` (sabab `GroupChatService` dagi izoh).</summary>
    private async Task<long> AttachmentLimitBytesAsync(CancellationToken ct)
    {
        var resolved = await settings.ResolveAsync(AttachmentLimitSetting, ct);

        var megabytes = SettingValueParser
            .TryReadDecimal(AttachmentLimitSetting, resolved.Value, out var value)
            ? value
            : decimal.Parse(AttachmentLimitSetting.DefaultValue, CultureInfo.InvariantCulture);

        return (long)megabytes * 1024 * 1024;
    }

    private async Task TryDeleteFromStorageAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            await storage.DeleteAsync(objectKey, ct);
        }
        catch (ServiceUnavailableException ex)
        {
            DirectMessageAttachmentLog.OrphanedObject(logger, ex, objectKey);
        }
    }

    private static AttachmentKind ToAttachmentKind(MediaCategories category) => category switch
    {
        MediaCategories.Audio => AttachmentKind.Audio,
        MediaCategories.Document => AttachmentKind.Document,
        _ => AttachmentKind.Image,
    };

    private static string SuggestAttachmentFileName(AttachmentRow row)
    {
        if (row.FileName is { Length: > 0 } name) return name;

        var extension = Path.GetExtension(row.ObjectKey.AsSpan());

        var prefix = row.Kind switch
        {
            AttachmentKind.Audio => "ovoz",
            AttachmentKind.Document => "hujjat",
            _ => "rasm",
        };

        return string.Create(CultureInfo.InvariantCulture, $"dm-{prefix}-{row.Id}{extension}");
    }

    private static PayloadTooLargeException AttachmentTooLarge(long limitBytes)
    {
        var megabytes = (limitBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture);

        return new PayloadTooLargeException(
            $"Fayl hajmi {megabytes} MB dan oshmasligi kerak. Chegarani administrator "
            + $"sozlamalardan (`{SettingsRegistry.Keys.LessonImageMaxMb}`) o'zgartira oladi.");
    }

    private static readonly SettingDefinition AttachmentLimitSetting =
        SettingsRegistry.TryGet(SettingsRegistry.Keys.LessonImageMaxMb, out var definition)
            ? definition
            : throw new InvalidOperationException(
                $"Registrda '{SettingsRegistry.Keys.LessonImageMaxMb}' sozlamasi yo'q.");

    /// <summary>Tekshirilgan, lekin HALI YOZILMAGAN fayl.</summary>
    private sealed record PreparedAttachment(LessonAssetUpload File, MediaSignature Signature);

    /// <summary>Biriktirmani o'qish uchun kerakli TOR proyeksiya.</summary>
    private sealed record AttachmentRow(
        long Id,
        long StudentId,
        long StaffId,
        string ObjectKey,
        string ContentType,
        string? FileName,
        long SizeBytes,
        AttachmentKind Kind);

    // ================================================================= o'qildi

    public async Task<MarkReadResultDto> MarkReadAsync(
        long userId, long peerId, CancellationToken ct = default)
    {
        var pair = await ResolvePairAsync(userId, peerId, ct);

        // ★ FAQAT O'QILMAGANLAR TORTILADI. Ularning soni 1:1 suhbatda
        // tabiiy ravishda kichik, shuning uchun kuzatiladigan (tracked)
        // yangilash tanlandi: qoida Domain'da qoladi (`MarkRead` faqat
        // QARSHI tomon xabarini belgilaydi va idempotent), `UpdatedAt`
        // esa avtomatik yoziladi. `ExecuteUpdate` bilan ikkalasi ham
        // yo'qolardi va shart SQL'da qayta yozilib, ikkinchi haqiqat
        // manbai paydo bo'lardi.
        var unreadQuery = db.DirectMessages.AsTracking()
            .Where(m => m.StudentId == pair.StudentId
                     && m.StaffId == pair.StaffId
                     && m.SenderId != userId);

        unreadQuery = pair.ViewerIsStudent
            ? unreadQuery.Where(m => !m.ReadByStudent)
            : unreadQuery.Where(m => !m.ReadByStaff);

        var unread = await unreadQuery.ToListAsync(ct);

        if (unread.Count == 0)
            return new MarkReadResultDto(0, 0);

        var now = clock.GetUtcNow();
        var marked = unread.Count(message => message.MarkRead(userId, now));

        await db.SaveChangesAsync(ct);

        return new MarkReadResultDto(marked, 0);
    }

    /// <inheritdoc />
    public async Task MarkAttachmentListenedAsync(
        long userId, long attachmentId, CancellationToken ct = default)
    {
        var attachment = await db.DirectMessageAttachments.AsTracking()
            .Include(a => a.Message)
            .FirstOrDefaultAsync(a => a.Id == attachmentId, ct)
            ?? throw new NotFoundException(nameof(DirectMessageAttachment), attachmentId);

        var message = attachment.Message!;

        // 🔴 Ruxsat — `OpenAttachmentAsync` dagi AYNI qoida: faqat juftlik a'zosi.
        var peerId = userId == message.StudentId ? message.StaffId : message.StudentId;
        await ResolvePairAsync(userId, peerId, ct);

        if (attachment.Kind != AttachmentKind.Audio) return;
        if (message.SenderId == userId) return;          // o'z ovozini eshitish hisob emas
        if (attachment.ListenedAt is not null) return;   // birinchi vaqt saqlanadi

        attachment.ListenedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Xabarni shu muddat ichida o'chirish mumkin (2026-12-04).</summary>
    public static readonly TimeSpan DeleteWindow = TimeSpan.FromHours(24);

    /// <inheritdoc />
    public async Task DeleteMessageAsync(long userId, long messageId, CancellationToken ct = default)
    {
        var message = await db.DirectMessages.AsTracking()
            .Include(m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new NotFoundException(nameof(DirectMessage), messageId);

        if (message.SenderId != userId)
            throw new ForbiddenException("Faqat o'z xabaringizni o'chira olasiz.");

        if (clock.GetUtcNow() - message.SentAt > DeleteWindow)
        {
            throw new ConflictException(
                "Xabarni faqat yuborilganidan keyin 24 soat ichida o'chirish mumkin.");
        }

        var keys = message.Attachments.Select(a => a.ObjectKey).ToList();

        db.DirectMessages.Remove(message);
        await db.SaveChangesAsync(ct);

        // Ombor — bazadan KEYIN: o'chirish xato bersa ham xabar yo'qoldi,
        // yetim obyektni saqlash muddati tozalovchisi baribir oladi.
        foreach (var key in keys)
        {
            try
            {
                await storage.DeleteAsync(key, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                DirectMessageAttachmentLog.OrphanedObject(logger, ex, key);
            }
        }
    }

    // ================================================================= dars savollari

    /// <summary>
    /// ════════════════════════════════════════════════════════════════════
    /// R40 — DARS SAVOLLARI NAVBATI (xodim ko'rinishi)
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// ★ RUXSAT SHU YERDA QAYTA TEKSHIRILMAYDI va bu XATO EMAS: filtr
    /// `StaffId == userId`, ya'ni so'rovning O'ZI ko'ruvchini o'z
    /// juftliklari bilan cheklaydi. Xodim boshqa birovning yozishmasini
    /// ko'rish uchun o'sha yozishmaning XODIM tomoni bo'lishi kerak
    /// bo'lardi. `ResolvePairAsync` esa suhbat KALITINI chiqarish uchun
    /// kerak — bu yerda kalit allaqachon ma'lum.
    ///
    /// ⚠️ Shu sababli ro'yxatda BIRIKTIRUV BEKOR QILINGAN eski suhbatlar
    /// ham ko'rinadi (kurator guruhdan olib tashlangan bo'lsa). Bu bugungi
    /// xatti-harakat bilan bir xil emas, lekin ONGLI: navbat — yozilgan
    /// savollar tarixi, va yozilgan savol biriktiruv o'zgargani uchun
    /// yo'qolib ketmasligi kerak. Suhbatni OCHISH esa avvalgidek
    /// `ResolvePairAsync` dan o'tadi, ya'ni javob yozish uchun mas'uliyat
    /// SAQLANGAN bo'lishi shart.
    ///
    /// TARTIB: javobsizlar tepada, ular ichida ESKISI birinchi — ya'ni
    /// eng uzoq kutgan savol birinchi bo'ladi ("ketma-ketlik bo'yicha").
    /// </summary>
    public async Task<IReadOnlyList<LessonQuestionDto>> ListLessonQuestionsAsync(
        long userId, int take, CancellationToken ct = default)
    {
        var user = await LoadUserAsync(userId, ct);

        // O'quvchi hech qachon `StaffId` bo'lmaydi, ya'ni natija baribir
        // bo'sh bo'lardi. Ochiq 403 esa "bu ekran senga emas" deb aytadi.
        if (user.Role == UserRole.Student)
            throw new ForbiddenException("Dars savollari navbati faqat xodim uchun.");

        take = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);

        // ★ FAQAT O'QUVCHI YOZGAN xabarlar: xodimning o'z javobi ham
        // `ModuleLessonId` bilan saqlanadi (u kontekstni qaytaradi), lekin
        // u SAVOL emas — navbatda o'z javobingni ko'rish ma'nosiz bo'lardi.
        var rows = db.DirectMessages.AsNoTracking()
            .Where(m => m.StaffId == userId
                     && m.ModuleLessonId != null
                     && m.SenderId == m.StudentId);

        /*
          🔴 TARTIB DTO'DAN OLDIN HISOBLANADI — VA BU MAJBURIY.

          Avvalgi ko'rinishda `Select(... new LessonQuestionDto(...))` dan
          KEYIN `OrderBy(q => q.Answered)` yozilgan edi. `Answered` — DTO
          konstruktoriga uzatilgan ICHMA-ICH so'rov natijasi, ya'ni EF uni
          SQL `ORDER BY` ga o'gira olmaydi va butun so'rov
          "could not be translated" bilan **500** qaytarardi.

          ★ Yechim: `Answered` anonim turga chiqariladi, saralash O'SHA
          maydon bo'yicha bajariladi va DTO eng oxirida yig'iladi. Bu
          bosqichlarning hammasi bitta SQL'ga tushadi — mijoz tomonda
          baholash (`AsEnumerable`) YO'Q, ya'ni `Take(take)` ham serverda
          qoladi va butun jadval o'qilmaydi.

          ★ `OrderBy(bool)`: `false` (javobsiz) — `0`, ya'ni TEPADA. Talab
          aynan shu ("javobsizlar tepada").
        */
        var items = await rows
            .Select(m => new
            {
                Message = m,

                // "Javob berilganmi" — AYNI juftlikda shu savoldan KEYIN
                // xodim yozgan xabar bormi. Ichma-ich so'rov asosiy
                // `(StudentId, StaffId, Id)` indeksidan o'qiladi.
                Answered = db.DirectMessages.Any(r => r.StudentId == m.StudentId
                                                   && r.StaffId == m.StaffId
                                                   && r.SenderId == m.StaffId
                                                   && r.Id > m.Id),
            })
            .OrderBy(x => x.Answered)
            .ThenBy(x => x.Message.SentAt)
            .ThenBy(x => x.Message.Id)
            .Take(take)
            .Select(x => new LessonQuestionDto(
                x.Message.Id,
                x.Message.StudentId,
                x.Message.Student!.FullName,
                null,
                x.Message.ModuleLessonId!.Value,
                x.Message.ModuleLesson!.Name,
                x.Message.Body,
                x.Message.SentAt,
                x.Answered,
                x.Message.ReadByStaff))
            .ToListAsync(ct);

        if (items.Count == 0) return items;

        // Guruh nomi ALOHIDA so'rovda — proyeksiya ichida bo'lsa har savol
        // uchun bittadan ichma-ich `SELECT` ketardi, bir o'quvchining esa
        // o'nlab savoli bo'ladi.
        var groupNames = await GroupNamesAsync(
            items.ConvertAll(q => q.PeerId).Distinct().ToList(), ct);

        return items.ConvertAll(q => q with { GroupName = groupNames.GetValueOrDefault(q.PeerId) });
    }

    // ================================================================= ruxsat

    /// <summary>
    /// ========================================================================
    /// RUXSATNING YAGONA JOYI
    /// ========================================================================
    ///
    /// <c>(userId, peerId)</c> juftligidan suhbat kalitini
    /// <c>(StudentId, StaffId)</c> chiqaradi. Juftlik qoidaga mos kelmasa
    /// bu yerda 403 bo'ladi — ya'ni HECH BIR metod tekshiruvni "unutib"
    /// qololmaydi, chunki suhbat kalitini boshqa yo'l bilan olishning
    /// iloji yo'q.
    /// </summary>
    private async Task<ConversationPair> ResolvePairAsync(
        long userId, long peerId, CancellationToken ct)
    {
        if (userId == peerId)
            throw new ForbiddenException("O'zingiz bilan yozisha olmaysiz.");

        var user = await LoadUserAsync(userId, ct);

        if (user.Role == UserRole.Student)
        {
            // ═══════════════════════════════════════════════════════════
            // 🔴 R40 — TENGLIK O'RNIGA TO'PLAMGA TEGISHLILIK
            //
            // Ilgari bu yerda `curator.Id != peerId` turardi, ya'ni
            // o'quvchida bitta ruxsat etilgan suhbatdosh bor deb
            // hisoblanardi. Endi ular bir nechta bo'lishi mumkin
            // (`Group.QuestionResponderRole == Both`).
            //
            // ★ DARVOZA KUCHINI YO'QOTMADI: ro'yxat o'sha `StaffResponsibility`
            //   qoidasidan keladi, ya'ni "o'zi tanlagan istalgan xodim"
            //   EMAS. Ro'yxatdan tashqaridagi har qanday `peerId` — 403.
            //
            // ★ VA IKKI SUHBAT BIR-BIRIDAN YOPIQ: kalit
            //   `(StudentId, StaffId)` bo'lgani uchun ustoz kuratorning
            //   yozishmasini so'rasa o'z juftligini oladi, o'zganikini
            //   emas. Aynan shu sabab `DirectMessage.cs` dagi eski tizim
            //   sizib chiqishi (shaxsiy savol butun sinfga ko'rinib
            //   qolgani) bu yerda TAKRORLANMAYDI.
            // ═══════════════════════════════════════════════════════════
            var responders = await curators.ResolveRespondersAsync(user.Id, ct);

            if (responders.Count == 0)
                throw new NotFoundException("Yordamchi ustoz", peerId);

            var peerStaff = responders.FirstOrDefault(u => u.Id == peerId)
                ?? throw new ForbiddenException("Bu suhbatga ruxsatingiz yo'q.");

            return new ConversationPair(
                user.Id, peerStaff.Id, ViewerIsStudent: true, peerStaff.FullName);
        }

        // XODIM. Ruxsat ROLGA emas, BIRIKTIRUVGA qarab beriladi: kim
        // guruhga kurator qilib qo'yilgan bo'lsa — o'shaning o'quvchisi.
        // Shu sabab admin ham avtomatik kira olmaydi (izoh interfeysda).
        var studentIds = await curators.StudentIdsAsync(user.Id, ct);

        if (!studentIds.Contains(peerId))
            throw new ForbiddenException("Bu o'quvchi sizga biriktirilmagan.");

        var peer = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == peerId, ct)
            ?? throw new NotFoundException(nameof(User), peerId);

        return new ConversationPair(peer.Id, user.Id, ViewerIsStudent: false, peer.FullName);
    }

    // ================================================================= yordamchi

    private async Task<int> UnreadCountAsync(ConversationPair pair, CancellationToken ct)
    {
        var query = db.DirectMessages.AsNoTracking()
            .Where(m => m.StudentId == pair.StudentId && m.StaffId == pair.StaffId);

        return pair.ViewerIsStudent
            ? await query.CountAsync(m => m.SenderId != pair.StudentId && !m.ReadByStudent, ct)
            : await query.CountAsync(m => m.SenderId != pair.StaffId && !m.ReadByStaff, ct);
    }

    private async Task<Dictionary<long, DirectMessage>> LoadLastMessagesAsync(
        List<long> messageIds, CancellationToken ct)
    {
        if (messageIds.Count == 0) return [];

        return await db.DirectMessages.AsNoTracking()
            .Include(m => m.Attachments)
            .Where(m => messageIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, ct);
    }

    /// <summary>
    /// O'quvchi -> guruh nomi (kurator ro'yxatida ko'rsatiladi).
    /// Bitta o'quvchi bir nechta guruhda bo'lsa birinchisi olinadi.
    /// </summary>
    private async Task<Dictionary<long, string>> GroupNamesAsync(
        IReadOnlyCollection<long> studentIds, CancellationToken ct)
    {
        var rows = await db.GroupMembers.AsNoTracking()
            .Where(m => studentIds.Contains(m.StudentId)
                     && m.Status == MemberStatus.Active
                     && m.Group!.Type == GroupType.Group
                     && m.Group.IsActive)
            .OrderBy(m => m.Id)
            .Select(m => new { m.StudentId, GroupName = m.Group!.Name })
            .ToListAsync(ct);

        var names = new Dictionary<long, string>(rows.Count);

        foreach (var row in rows)
            names.TryAdd(row.StudentId, row.GroupName);

        return names;
    }

    private async Task<Dictionary<long, string>> LessonNamesAsync(
        IReadOnlyCollection<DirectMessage> messages, CancellationToken ct)
    {
        var lessonIds = messages
            .Where(m => m.ModuleLessonId is not null)
            .Select(m => m.ModuleLessonId!.Value)
            .Distinct()
            .ToList();

        if (lessonIds.Count == 0) return [];

        return await db.ModuleLessons.AsNoTracking()
            .Where(l => lessonIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name, ct);
    }

    private async Task<User> LoadUserAsync(long userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(User), userId);

        if (!user.IsActive)
            throw new ForbiddenException("Profilingiz faol emas.");

        return user;
    }

    private static ConversationDto BuildConversation(
        long peerId,
        string peerName,
        UserRole peerRole,
        string? groupName,
        ThreadStats? stats,
        DirectMessage? last,
        long viewerId) =>
        new(peerId,
            peerName,
            peerRole.ToString(),
            groupName,
            last?.Id,
            last is null ? null : Preview(last),
            last?.SentAt,
            last is null ? null : last.SenderId == viewerId,
            stats?.UnreadCount ?? 0);

    /// <summary>
    /// ★ IZOHSIZ BIRIKTIRMA (2026-08-17): matn bo'sh bo'lsa (faqat rasm/fayl
    /// yuborilgan bo'lsa), ro'yxatda bo'sh qator o'rniga "📎 N ta fayl"
    /// ko'rinadi — aks holda suhbat ro'yxatida "hech narsa yozilmagan"
    /// degan yolg'on taassurot qolardi.
    /// </summary>
    private static string Preview(DirectMessage message)
    {
        if (message.Body.Length > 0)
            return message.Body.Length <= PreviewLength ? message.Body : message.Body[..PreviewLength];

        var count = message.Attachments.Count;

        return count switch
        {
            0 => message.Body,
            1 => "📎 1 ta fayl",
            _ => string.Create(CultureInfo.InvariantCulture, $"📎 {count} ta fayl"),
        };
    }

    private static DirectMessageDto Map(
        DirectMessage message,
        long viewerId,
        ConversationPair pair,
        IReadOnlyDictionary<long, string> lessonNames)
    {
        var mine = message.SenderId == viewerId;

        // "Suhbatdosh o'qidimi" faqat MENING xabarim uchun ma'noli.
        var readByPeer = !mine
            || (pair.ViewerIsStudent ? message.ReadByStaff : message.ReadByStudent);

        return new DirectMessageDto(
            message.Id,
            message.SenderId,
            mine ? "Siz" : pair.PeerName,
            mine,
            message.Body,
            message.ModuleLessonId,
            message.ModuleLessonId is { } id ? lessonNames.GetValueOrDefault(id) : null,
            message.SentAt,
            readByPeer,
            MapAttachments(message.Attachments));
    }

    /// <summary>
    /// `GroupChatService.MapAttachments` bilan AYNI naqsh: tartib
    /// ANIQ qo'yiladi (EF `Include` navigatsiya tartibini kafolatlamaydi).
    /// </summary>
    private static List<DirectMessageAttachmentDto> MapAttachments(
        IEnumerable<DirectMessageAttachment> attachments) =>
        attachments
            .OrderBy(a => a.Position)
            .ThenBy(a => a.Id)
            .Select(a => new DirectMessageAttachmentDto(
                a.Id, a.Kind, a.ContentType, a.FileName, a.SizeBytes, a.DurationSec, a.ListenedAt))
            .ToList();

    private static ValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

    /// <summary>Fayl bilan bog'liq xatolar uchun qisqartma — maydon doim <c>"files"</c>.</summary>
    private static ValidationException Invalid(string message) => Invalid("files", message);

    // ---------------------------------------------------------------- ichki shakllar

    /// <summary>Suhbat kaliti + ko'ruvchi qaysi tomonda turgani.</summary>
    private sealed record ConversationPair(
        long StudentId, long StaffId, bool ViewerIsStudent, string PeerName);

    private sealed record ThreadStats(long PeerId, long LastMessageId, int UnreadCount);

    private sealed record PeerRow(long Id, string FullName, UserRole Role);
}

/// <summary>Manba-generatsiyali loglar (CA1848).</summary>
internal static partial class DirectMessageAttachmentLog
{
    [LoggerMessage(
        EventId = 5330,
        Level = LogLevel.Warning,
        Message = "DM biriktirmasining ombordagi obyekti o'chirilmadi — YETIM qoldi "
                  + "(bazaga yozish bekor qilingan). key={Key}")]
    internal static partial void OrphanedObject(ILogger logger, Exception exception, string key);

    [LoggerMessage(
        EventId = 5331,
        Level = LogLevel.Warning,
        Message = "DM saqlandi, lekin Telegram turtkisi navbatga qo'yilmadi. message={MessageId}")]
    internal static partial void NudgeFailed(ILogger logger, Exception exception, long messageId);
}
