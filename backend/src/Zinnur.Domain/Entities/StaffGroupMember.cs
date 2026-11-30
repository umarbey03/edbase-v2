using Zinnur.Domain.Common;

namespace Zinnur.Domain.Entities;

/// <summary>
/// Ustozlar guruhining tinglovchisi — ustoz yoki kurator (2026-11-30).
///
/// ★ NIMA UCHUN <see cref="GroupMember"/> EMAS: o'quvchi a'zoligiga to'lov,
///   ball, oylik koeffitsienti, to'kilish hisoboti va "bir vaqtda bitta
///   guruh" qoidasi bog'langan. Xodimni u yerga qo'shish bularning hammasini
///   chalkashtirardi. Alohida jadval — o'quvchi tizimi umuman ko'rmaydi.
/// </summary>
public class StaffGroupMember : BaseEntity
{
    public long GroupId { get; set; }

    public Group? Group { get; set; }

    public long UserId { get; set; }

    public User? User { get; set; }

    /// <summary>Kim qo'shgan (admin, o'quv bo'limi yoki metodist).</summary>
    public long? AddedById { get; set; }
}
