using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zinnur.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearCourseAssignmentGraderRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // R33 dan oldin yaratilgan KURS vazifalarida tekshiruvchi qolgan edi va
            // domen qoidasi ularni tahrirlashni butunlay to'sardi (409). Kurs vazifasida
            // tekshiruvchini guruh sozlamasi belgilaydi — eski qiymat o'chiriladi.
            migrationBuilder.Sql(
                """UPDATE "Assignments" SET "GraderRole" = NULL WHERE "GroupId" IS NULL AND "GraderRole" IS NOT NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Qaytarib bo'lmaydi: eski qiymat noto'g'ri holat edi.
        }
    }
}
