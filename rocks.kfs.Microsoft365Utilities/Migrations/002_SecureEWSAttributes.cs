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
using Rock.Plugin;

namespace rocks.kfs.Microsoft365Utilities.Migrations
{
    /// <summary>
    /// Adds the EWS Allowed Calendar Mailboxes global attribute and limits the EWS global attributes to Rock Administrators.
    /// The EWS Calendar Items shortcode now reads these values on the server, so no other role needs to see them.
    /// </summary>
    [MigrationNumber( 2, "17.8" )]
    public class SecureEWSAttributes : Migration
    {
        private const string APPLICATION_ID_ATTRIBUTE = "467C0F95-BAB9-49E9-B675-6AD59EB221D8";
        private const string TENANT_ID_ATTRIBUTE = "12D2D842-8806-402D-BCD7-E9E81D9FDEAB";
        private const string SECRET_ATTRIBUTE = "8CDE7476-506B-4F39-B2BE-5E4102F3C9F3";
        private const string ALLOWED_MAILBOXES_ATTRIBUTE = "D51F2EFE-4C40-46F4-A233-9B0D32982B67";

        /// <summary>
        /// The commands to run when the migration is applied.
        /// </summary>
        public override void Up()
        {
            // Not overwritten if it already exists, so an administrator's list is kept on replay.
            RockMigrationHelper.AddGlobalAttribute( Rock.SystemGuid.FieldType.MEMO, "", "", "EWS Allowed Calendar Mailboxes", "The mailbox addresses the KFS - EWS Calendar Items shortcode may read or impersonate. Separate addresses with commas, semicolons or new lines. Any other mailbox is refused.", 0, "", ALLOWED_MAILBOXES_ATTRIBUTE, "rocks.kfs.EWSAllowedCalendarMailboxes", false );

            // Each rule is only added if a matching rule does not already exist.
            AddAdministratorOnlySecurity( APPLICATION_ID_ATTRIBUTE, "12839947-FCCD-4889-913D-563BADD6BAFD", "DA9546D6-703F-44E2-B1D7-35BB6029E00B", "639C11C6-608C-4DBD-B4D6-0F41CA2BE9E8", "3AA4163B-0AE2-4C8D-BB8C-ACCE4B94451A" );
            AddAdministratorOnlySecurity( TENANT_ID_ATTRIBUTE, "8E32D403-6AB3-4EE2-904E-3583EB7EDBFF", "245432E4-7006-48EF-89B1-5C424B72944A", "6810F310-63F7-40F5-9246-5FA8E01BE471", "610711D5-E551-4716-99D5-1C564E6A751D" );
            AddAdministratorOnlySecurity( SECRET_ATTRIBUTE, "B6EDCD8F-7F1A-48B1-85AF-41B9934237DF", "B32C4DDC-35CA-40CC-ABE5-7419754BA839", "EDD0587D-BB3B-4C9E-B065-8F4FC81ABF5C", "31D9E771-7220-4EDD-B7CA-540E9CD09AC3" );
            AddAdministratorOnlySecurity( ALLOWED_MAILBOXES_ATTRIBUTE, "B9A11990-FA76-40CA-98E3-9EE5A070F515", "710C326C-9837-46C1-B58B-800FCC3977D4", "A06A327C-4303-473A-882E-C77119DC70B3", "285BD999-C6CE-42B2-88EC-8B9C78EF19B7" );
        }

        /// <summary>
        /// The commands to undo a migration from a specific version.
        /// </summary>
        public override void Down()
        {
            // Down migrations are not yet supported in plug-in migrations.
        }

        /// <summary>
        /// Allows View and Edit for Rock Administrators and denies them to all other users.
        /// </summary>
        private void AddAdministratorOnlySecurity( string attributeGuid, string allowViewGuid, string allowEditGuid, string denyViewGuid, string denyEditGuid )
        {
            RockMigrationHelper.AddSecurityAuthForAttribute( attributeGuid, 0, Rock.Security.Authorization.VIEW, true, Rock.SystemGuid.Group.GROUP_ADMINISTRATORS, 0, allowViewGuid );
            RockMigrationHelper.AddSecurityAuthForAttribute( attributeGuid, 0, Rock.Security.Authorization.EDIT, true, Rock.SystemGuid.Group.GROUP_ADMINISTRATORS, 0, allowEditGuid );
            RockMigrationHelper.AddSecurityAuthForAttribute( attributeGuid, 1, Rock.Security.Authorization.VIEW, false, null, ( int ) Rock.Model.SpecialRole.AllUsers, denyViewGuid );
            RockMigrationHelper.AddSecurityAuthForAttribute( attributeGuid, 1, Rock.Security.Authorization.EDIT, false, null, ( int ) Rock.Model.SpecialRole.AllUsers, denyEditGuid );
        }
    }
}
