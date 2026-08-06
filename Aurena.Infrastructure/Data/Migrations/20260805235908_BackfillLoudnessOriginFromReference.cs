using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillLoudnessOriginFromReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AddTrackLoudnessOrigin backfilled every pre-provenance row to None (0), orphaning the source of
            // values that were really Sound Check tags or deep analyses. Recover it from the reference level
            // stamped at measurement time, which each producer sets to a fixed constant:
            //   -16.5 LUFS  -> Apple Sound Check (LoudnessOrigin.AppleSoundCheck = 1)
            //   -18.0 LUFS  -> deep analysis / ReplayGain (both target -18). This library carries no
            //                  ReplayGain, so -18 is a deep analysis (LoudnessOrigin.DeepAnalysis = 3).
            // Recovering the origin fixes the badge tooltip AND restores the precedence guard, so a later tag
            // scan can no longer clobber a deep measurement (the exact regression the None backfill created).
            // Only rows still marked None are touched; anything already stamped by a post-feature scan is left.
            migrationBuilder.Sql(
                "UPDATE Aud_TrackLoudness SET Origin = 1 WHERE Origin = 0 AND ReferenceLufs = -16.5;");
            migrationBuilder.Sql(
                "UPDATE Aud_TrackLoudness SET Origin = 3 WHERE Origin = 0 AND ReferenceLufs = -18.0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op: reversing would only re-orphan provenance to None, which carries no information.
        }
    }
}
