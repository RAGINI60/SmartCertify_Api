using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCertify.Infrastructure.Migrations
{
    /// <summary>
    /// Exams.UserId: int → UserProfile  becomes  Guid → Users.
    /// Hand-written SQL because SQL Server can't ALTER an int column to uniqueidentifier
    /// (the AlterColumn EF generated would fail). Exams was empty when this was written.
    /// </summary>
    public partial class LinkExamsToUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM Exams)
    THROW 50000, 'Exams has rows: migrate them before running LinkExamsToUsers.', 1;

IF OBJECT_ID('FK_Exams_UserId', 'F') IS NOT NULL
    ALTER TABLE Exams DROP CONSTRAINT FK_Exams_UserId;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Exams_UserId' AND object_id = OBJECT_ID('Exams'))
    DROP INDEX IX_Exams_UserId ON Exams;

ALTER TABLE Exams DROP COLUMN UserId;
ALTER TABLE Exams ADD UserId uniqueidentifier NOT NULL;

CREATE INDEX IX_Exams_UserId ON Exams(UserId);
ALTER TABLE Exams ADD CONSTRAINT FK_Exams_UserId FOREIGN KEY (UserId) REFERENCES Users(Id);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM Exams)
    THROW 50000, 'Exams has rows: they cannot be mapped back to UserProfile automatically.', 1;

ALTER TABLE Exams DROP CONSTRAINT FK_Exams_UserId;
DROP INDEX IX_Exams_UserId ON Exams;
ALTER TABLE Exams DROP COLUMN UserId;
ALTER TABLE Exams ADD UserId int NOT NULL;
ALTER TABLE Exams ADD CONSTRAINT FK_Exams_UserId FOREIGN KEY (UserId) REFERENCES UserProfile(UserId);
");
        }
    }
}
