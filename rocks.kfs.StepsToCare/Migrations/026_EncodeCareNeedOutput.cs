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

namespace rocks.kfs.StepsToCare.Migrations
{
    /// <summary>
    /// HTML-encodes care need details, names and note template values in the shipped Lava templates
    /// (system communications, the Care Dashboard Quick Note Status Template and the kfsnotepopover shortcode).
    /// Each REPLACE uses a case-sensitive collation and only matches the unencoded form, so the migration is replayable
    /// and leaves customized templates that no longer contain the original merge field untouched.
    /// </summary>
    [MigrationNumber( 26, "1.16.0" )]
    public class EncodeCareNeedOutput : Migration
    {
        private const string CareDashboardBlockTypeGuid = "AF14CB6C-F915-4449-9CB7-7C44B624B051";
        private const string KfsNotePopoverShortcodeGuid = "AB79EC07-F404-43DC-8F79-9A2AF87F04C6";

        /// <summary>
        /// The commands to run to migrate plugin to the specific version
        /// </summary>
        public override void Up()
        {
            // System communications: care need details are HTML email content.
            Sql( @"
UPDATE [SystemCommunication]
SET [Body] = REPLACE( REPLACE( [Body] COLLATE Latin1_General_CS_AS,
        '{{ CareNeed.Details }}', '{{ CareNeed.Details | Escape }}' ),
        '{{ careNeed.Details }}', '{{ careNeed.Details | Escape }}' )
WHERE [Guid] IN (
        '" + SystemGuid.SystemCommunication.CARE_NEED_ASSIGNED + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_FOLLOWUP + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_TOUCH_NEEDED + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_OUTSTANDING_NEEDS + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_FOLLOWUP_WITH_ACTIONS + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_TOUCH_NEEDED_WITH_ACTIONS + @"' )
    AND ( [Body] LIKE '%{{ CareNeed.Details }}%' COLLATE Latin1_General_CS_AS
        OR [Body] LIKE '%{{ careNeed.Details }}%' COLLATE Latin1_General_CS_AS )" );

            // System communications: note template text is also HTML email content (the SMS text is left as it is).
            Sql( @"
UPDATE [SystemCommunication]
SET [Body] = REPLACE( REPLACE( [Body] COLLATE Latin1_General_CS_AS,
        '{{ template.Note }}', '{{ template.Note | Escape }}' ),
        '{{ TouchTemplate.NoteTemplate.Note }}', '{{ TouchTemplate.NoteTemplate.Note | Escape }}' )
WHERE [Guid] IN (
        '" + SystemGuid.SystemCommunication.CARE_NEED_ASSIGNED + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_FOLLOWUP + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_TOUCH_NEEDED + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_OUTSTANDING_NEEDS + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_FOLLOWUP_WITH_ACTIONS + @"',
        '" + SystemGuid.SystemCommunication.CARE_NEED_TOUCH_NEEDED_WITH_ACTIONS + @"' )
    AND ( [Body] LIKE '%{{ template.Note }}%' COLLATE Latin1_General_CS_AS
        OR [Body] LIKE '%{{ TouchTemplate.NoteTemplate.Note }}%' COLLATE Latin1_General_CS_AS )" );

            // Care Dashboard "Quick Note Status Template": default value and any saved block values.
            Sql( @"
DECLARE @BlockTypeId INT = ( SELECT TOP 1 [Id] FROM [BlockType] WHERE [Guid] = '" + CareDashboardBlockTypeGuid + @"' )
DECLARE @BlockEntityTypeId INT = ( SELECT TOP 1 [Id] FROM [EntityType] WHERE [Guid] = '" + Rock.SystemGuid.EntityType.BLOCK + @"' )

IF @BlockTypeId IS NOT NULL AND @BlockEntityTypeId IS NOT NULL
BEGIN
    DECLARE @AttributeId INT = (
        SELECT TOP 1 [Id] FROM [Attribute]
        WHERE [EntityTypeId] = @BlockEntityTypeId
            AND [EntityTypeQualifierColumn] = 'BlockTypeId'
            AND [EntityTypeQualifierValue] = CAST( @BlockTypeId AS NVARCHAR(10) )
            AND [Key] = 'QuickNoteStatusTemplate' )

    IF @AttributeId IS NOT NULL
    BEGIN
        UPDATE [Attribute]
        SET [DefaultValue] = REPLACE( REPLACE( REPLACE( [DefaultValue] COLLATE Latin1_General_CS_AS,
                '{{ CareNeed.Details }}', '{{ CareNeed.Details | Escape }}' ),
                '{{ CareNeed.PersonAlias.Person.FullName }}', '{{ CareNeed.PersonAlias.Person.FullName | Escape }}' ),
                '{{ template.NoteTemplate.Note }}', '{{ template.NoteTemplate.Note | Escape }}' )
        WHERE [Id] = @AttributeId
            AND ( [DefaultValue] LIKE '%{{ CareNeed.Details }}%' COLLATE Latin1_General_CS_AS
                OR [DefaultValue] LIKE '%{{ CareNeed.PersonAlias.Person.FullName }}%' COLLATE Latin1_General_CS_AS
                OR [DefaultValue] LIKE '%{{ template.NoteTemplate.Note }}%' COLLATE Latin1_General_CS_AS )

        UPDATE [AttributeValue]
        SET [Value] = REPLACE( REPLACE( REPLACE( [Value] COLLATE Latin1_General_CS_AS,
                '{{ CareNeed.Details }}', '{{ CareNeed.Details | Escape }}' ),
                '{{ CareNeed.PersonAlias.Person.FullName }}', '{{ CareNeed.PersonAlias.Person.FullName | Escape }}' ),
                '{{ template.NoteTemplate.Note }}', '{{ template.NoteTemplate.Note | Escape }}' ),
            [IsPersistedValueDirty] = 1
        WHERE [AttributeId] = @AttributeId
            AND ( [Value] LIKE '%{{ CareNeed.Details }}%' COLLATE Latin1_General_CS_AS
                OR [Value] LIKE '%{{ CareNeed.PersonAlias.Person.FullName }}%' COLLATE Latin1_General_CS_AS
                OR [Value] LIKE '%{{ template.NoteTemplate.Note }}%' COLLATE Latin1_General_CS_AS )
    END
END" );

            /*
                12/9/26 - CLAUDE

                kfsnotepopover shortcode: note template text and icon are written into HTML inside a single-quoted
                JavaScript string (the popover content, rendered with sanitize:false). HTML encoding alone is not
                enough there: a backslash survives it and starts a JavaScript escape sequence (\x22, \x3c, ...) that
                decodes back into a quote or markup. So, after HTML encoding, single quotes and backslashes are also
                replaced with HTML character references, which JavaScript leaves alone and the browser decodes as
                plain attribute text. The backslash is captured into a variable instead of being written as a Lava
                string literal, so it does not depend on how the Lava engine handles escapes in string literals.

                Reason: Neutralise JavaScript escape sequences in the kfsnotepopover content string.
            */
            Sql( @"
UPDATE [LavaShortcode]
SET [Markup] = REPLACE( REPLACE( [Markup] COLLATE Latin1_General_CS_AS,
        'title=""{{ template.Note }}""', 'title=""{% capture kfsBackslash %}\{% endcapture %}{{ template.Note | Escape | Replace:""''"",""&#39;"" | Replace:kfsBackslash,""&#92;"" }}""' ),
        'class=""{{ template.Icon }}""', 'class=""{% capture kfsBackslash %}\{% endcapture %}{{ template.Icon | Escape | Replace:""''"",""&#39;"" | Replace:kfsBackslash,""&#92;"" }}""' )
WHERE [Guid] = '" + KfsNotePopoverShortcodeGuid + @"'
    AND ( [Markup] LIKE '%title=""{{ template.Note }}""%' COLLATE Latin1_General_CS_AS
        OR [Markup] LIKE '%class=""{{ template.Icon }}""%' COLLATE Latin1_General_CS_AS )" );
        }

        /// <summary>
        /// The commands to undo a migration from a specific version
        /// </summary>
        public override void Down()
        {
            // Down migrations are not supported in the plugin system.
        }
    }
}
