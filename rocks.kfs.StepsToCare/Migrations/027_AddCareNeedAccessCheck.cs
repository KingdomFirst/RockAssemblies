// <copyright>
// Copyright 2026 by Kingdom First Solutions
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
// </copyright>
//
using Rock;
using Rock.Plugin;

namespace rocks.kfs.StepsToCare.Migrations
{
    /// <summary>
    /// Registers the Care Need Access Check block and adds it to the Care Need History page, so the History Log block
    /// there is hidden for care needs the current person may not view (Rock versions before 17.11 do not check VIEW on
    /// the page context entity).
    /// </summary>
    [MigrationNumber( 27, "17.0" )]
    public class AddCareNeedAccessCheck : Migration
    {
        private const string CareNeedAccessCheckBlockTypeGuid = "54F1544A-740A-47A2-936D-29A5D4B7AA4C";
        private const string CareNeedHistoryPageGuid = "653F2B13-E828-4263-B12B-C419A1833197";
        private const string CareNeedHistoryAccessCheckBlockGuid = "22EE27E2-8A64-4FFA-B473-6CC97DE6FA1D";
        private const string RockInternalSiteGuid = "C2D29296-6A87-47A9-A753-EE4E9159C4C4";

        /// <summary>
        /// The commands to run to migrate plugin to the specific version
        /// </summary>
        public override void Up()
        {
            RockMigrationHelper.UpdateBlockType( "Care Need Access Check", "Checks that the current person may view the care need in the CareNeedId page parameter, and hides the other blocks on the page (such as the History Log) when they may not.", "~/Plugins/rocks_kfs/StepsToCare/CareNeedAccessCheck.ascx", "KFS > Steps To Care", CareNeedAccessCheckBlockTypeGuid );

            // Skipped if the block already exists, so the migration can be replayed.
            RockMigrationHelper.AddBlock( true, CareNeedHistoryPageGuid.AsGuid(), null, RockInternalSiteGuid.AsGuid(), CareNeedAccessCheckBlockTypeGuid.AsGuid(), "Care Need Access Check", "Main", @"", @"", 0, CareNeedHistoryAccessCheckBlockGuid );
        }

        /// <summary>
        /// The commands to undo a migration from a specific version
        /// </summary>
        public override void Down()
        {
            RockMigrationHelper.DeleteBlock( CareNeedHistoryAccessCheckBlockGuid );
            RockMigrationHelper.DeleteBlockType( CareNeedAccessCheckBlockTypeGuid );
        }
    }
}
