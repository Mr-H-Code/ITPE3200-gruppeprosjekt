using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ITPE3200.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OneBookingPerStudySession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_StudySessionId",
                table: "Bookings");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_StudySessionId",
                table: "Bookings",
                column: "StudySessionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_StudySessionId",
                table: "Bookings");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_StudySessionId",
                table: "Bookings",
                column: "StudySessionId");
        }
    }
}
