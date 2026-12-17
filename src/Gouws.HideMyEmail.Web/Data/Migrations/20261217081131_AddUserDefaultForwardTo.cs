using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gouws.HideMyEmail.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserDefaultForwardTo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefaultForwardTo",
                table: "AspNetUsers",
                type: "TEXT",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefaultForwardTo",
                table: "AspNetUsers");
        }
    }
}
