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
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

using Microsoft.Exchange.WebServices.Data;
using Microsoft.Identity.Client;

using Rock;
using Rock.Data;
using Rock.Lava;
using Rock.Lava.Shortcodes;
using Rock.Model;
using Rock.Security;
using Rock.Web.Cache;

namespace rocks.kfs.Microsoft365Utilities.Shortcodes
{
    /// <summary>
    /// Lava shortcode for displaying calendar items from a Microsoft Exchange mailbox.
    /// </summary>
    [LavaShortcodeMetadata(
        Name = "KFS - EWS Calendar Items",
        TagName = "ewscalendaritems",
        Description = "Retrieves a list of calendar items from a specified Microsoft Exchange shared calendar mailbox.",
        Documentation = @"<p>The KFS - EWS calendar items shortcode allows you to access calendar items from a specified Microsoft Exchange shared mailbox using the EWS managed API. Below is an example of how to use it.
            </p>
            <pre>{[ ewscalendaritems calendarmailbox:'example@kingdomfirstsolutions.com' impersonate:'user@kingdomfirstsolutions.com' ]}
    {% for calItem in CalendarItems %}
        {{ calItem.Subject }}
        {{ calItem.TextBody }}
        {{ calItem.Location }}
        {{ calItem.Start }}
        {{ calItem.End }}
    {% endfor %}
 {[ endewscalendaritems ]}</pre>
        <p>Setup:</p>
        <ul>
            <li>Enter the Azure application credentials in the global attributes <strong>EWS Azure Application ID</strong>, <strong>EWS Azure Tenant ID</strong> and <strong>EWS Azure Secret</strong>. The shortcode reads them on the server; they are not passed through Lava.</li>
            <li>List every mailbox the shortcode may read, and every account it may impersonate, in the global attribute <strong>EWS Allowed Calendar Mailboxes</strong> (separate addresses with commas, semicolons or new lines). Any other mailbox is refused. Only add mailboxes whose calendars may be shown to anyone who can edit Lava where the command is enabled.</li>
            <li>Enable the <strong>EWSCalendarItems</strong> Lava command only on the specific blocks or templates that use this shortcode, never in the <strong>Default Enabled Lava Commands</strong> global attribute. Anyone who can edit Lava where the command is enabled can display any allowed calendar.</li>
            <li>It is strongly recommended that the Azure application be limited to the allowed mailboxes in Exchange Online (application access policy or RBAC for Applications).</li>
        </ul>
        <p>Below is a list of available parameters.</p>
        <ul>
            <li><strong>calendarmailbox</strong> REQUIRED - The address of the mailbox for the target calendar. Must be listed in the EWS Allowed Calendar Mailboxes global attribute.</li>
            <li><strong>impersonate</strong> - The user account to impersonate that has access to the calendarmailbox. If not provided, the calendarmailbox address will be used. Must be listed in the EWS Allowed Calendar Mailboxes global attribute.</li>
            <li><strong>order</strong> - An optional parameter to change the ordering of the returned items based on their Start value. By default items are ordered by Start ascending. Set value to 'desc' will cause the results to be orded by Start descending.</li>
            <li><strong>daysback</strong> (0) - The number of days to look back to find calendar items.</li>
            <li><strong>daysforward</strong> (7) - The number of days to look forward to find calendar items.</li>
        </ul>
        <p>The shortcode returns a liquid object named CalendarItems that contains a list of calendar items pulled from the Exchange server that meet the requested parameters.</p>
        <p>Each calendar item in the list has the following merge fields available. Text values are already HTML encoded, so do not add the Escape filter to them.</p>
        <ul>
            <li><strong>Subject</strong> - The subject (HTML encoded).</li>
            <li><strong>Body</strong> - The full HTML body, with unsafe markup such as scripts removed.</li>
            <li><strong>TextBody</strong> - The plain text representation of the body (HTML encoded).</li>
            <li><strong>Location</strong> - The name of the location (HTML encoded).</li>
            <li><strong>Start</strong> - The start dateTime. (Time Zone is based on the authenticated Exchange user settings.)</li>
            <li><strong>End</strong> - The end dateTime.</li>
            <li><strong>DisplayTo</strong> - A text summarization of the To recipients (HTML encoded).</li>
            <li><strong>DisplayCc</strong> - A text summarization of the CC recipients (HTML encoded).</li>
            <li><strong>IsRecurring</strong> - A boolean indicating if the calendar item is part of a recurring series.</li>
        </ul>",
        Parameters = "calendarmailbox,impersonate,order,daysback,daysforward"
    )]

    public class EWSCalendarItemsShortcode : LavaShortcodeBase, ILavaBlock, ILavaSecured

    {
        private static readonly Regex Syntax = new Regex( @"(\w+)" );

        string _markup = string.Empty;
        string _enabledSecurityCommands = string.Empty;
        StringBuilder _blockMarkup = new StringBuilder();
        string _tagName = "ewscalendaritems";

        /// <summary>
        /// The Lava command that must be enabled for a template to use this shortcode.
        /// </summary>
        private const string LAVA_COMMAND = "EWSCalendarItems";

        /// <summary>
        /// The only Exchange endpoint the shortcode will send the access token to.
        /// </summary>
        private const string EWS_SERVER_URL = "https://outlook.office365.com/EWS/Exchange.asmx";

        /// <summary>
        /// The message shown on the page when the calendar cannot be loaded. Details go to the exception log.
        /// </summary>
        private const string GENERIC_ERROR_MESSAGE = "<div class='alert alert-warning'>Unable to load calendar items. See the exception log for details.</div>";

        // Global attribute keys (read on the server, never from the template)
        private const string GLOBAL_APPID_KEY = "rocks.kfs.EWSAppApplicationId";
        private const string GLOBAL_TENANTID_KEY = "rocks.kfs.EWSAppTenantId";
        private const string GLOBAL_APPSECRET_KEY = "rocks.kfs.EWSAppSecret";
        private const string GLOBAL_ALLOWED_MAILBOXES_KEY = "rocks.kfs.EWSAllowedCalendarMailboxes";

        // Reuse one confidential client so MSAL's in-memory token cache is used across page views.
        private static readonly object _clientLock = new object();
        private static string _cachedClientKey;
        private static IConfidentialClientApplication _cachedClient;

        // Keys
        const string CALENDAR_MAILBOX = "calendarmailbox";
        const string IMPERSONATE = "impersonate";
        const string ORDER = "order";
        const string DAYS_BACK = "daysback";
        const string DAYS_FORWARD = "daysforward";

        /// <summary>
        /// Specifies the type of Liquid element for this shortcode.
        /// </summary>
        public override LavaShortcodeTypeSpecifier ElementType
        {
            get
            {
                return LavaShortcodeTypeSpecifier.Block;
            }
        }

        /// <summary>
        /// Initializes the specified tag name.
        /// </summary>
        /// <param name="tagName">Name of the tag.</param>
        /// <param name="markup">The markup.</param>
        /// <param name="tokens">The tokens.</param>
        /// <exception cref="System.Exception">Could not find the variable to place results in.</exception>
        public override void OnInitialize( string tagName, string markup, List<string> tokens )
        {
            _markup = markup;
            base.OnInitialize( tagName, markup, tokens );

            // Get the block markup. The list of tokens contains all of the lava from the start tag to
            // the end of the template. This will pull out just the internals of the block.

            // We must take into consideration nested tags of the same type

            var endTagFound = false;

            var startTag = $@"{{\[\s*{_tagName}\s*\]}}";
            var endTag = $@"{{\[\s*end{_tagName}\s*\]}}";

            var childTags = 0;

            Regex regExStart = new Regex( startTag );
            Regex regExEnd = new Regex( endTag );

            string token;
            while ( ( token = tokens.Shift() ) != null )
            {

                Match startTagMatch = regExStart.Match( token );
                if ( startTagMatch.Success )
                {
                    childTags++; // increment the child tag counter
                    _blockMarkup.Append( token );
                }
                else
                {
                    Match endTagMatch = regExEnd.Match( token );

                    if ( endTagMatch.Success )
                    {
                        if ( childTags > 0 )
                        {
                            childTags--; // decrement the child tag counter
                            _blockMarkup.Append( token );
                        }
                        else
                        {
                            endTagFound = true;
                            break;
                        }
                    }
                    else
                    {
                        _blockMarkup.Append( token );
                    }
                }
            }

            if ( !endTagFound )
            {
                AssertMissingDelimitation();
            }
        }

        /// <summary>
        /// Renders the specified context.
        /// </summary>
        /// <param name="context">The context.</param>
        /// <param name="result">The result.</param>
        public override void OnRender( ILavaRenderContext context, TextWriter result )
        {
            // The shortcode uses the tenant's Exchange credentials, so it only runs where the Lava command is enabled.
            if ( !LavaSecurityHelper.IsAuthorized( context, LAVA_COMMAND ) )
            {
                result.Write( string.Format( LavaShortcodeBase.NotAuthorizedMessage, LAVA_COMMAND ) );
                return;
            }

            ExchangeCredentials oauthCreds = null;

            // Get enabled security commands
            _enabledSecurityCommands = context.GetEnabledCommands().JoinStrings( "," );

            using ( TextWriter writer = new StringWriter() )
            {
                var now = RockDateTime.Now;

                base.OnRender( context, writer );

                var parms = ParseMarkup( _markup, context );
                var mailbox = parms[CALENDAR_MAILBOX].Trim();
                var impersonate = parms[IMPERSONATE].Trim();
                if ( impersonate.IsNullOrWhiteSpace() )
                {
                    impersonate = mailbox;
                }

                if ( string.IsNullOrWhiteSpace( mailbox ) )
                {
                    return;
                }

                // Only mailboxes an administrator has allowed may be read or impersonated.
                var allowedMailboxes = GetAllowedMailboxes();
                if ( !allowedMailboxes.Contains( mailbox ) || !allowedMailboxes.Contains( impersonate ) )
                {
                    result.Write( "<div class='alert alert-warning'>The requested calendar mailbox is not allowed. An administrator must add it to the 'EWS Allowed Calendar Mailboxes' global attribute.</div>" );
                    return;
                }

                // Credentials are read and decrypted on the server only, never from the template.
                var globalAttributes = GlobalAttributesCache.Get();
                var applicationId = GetDecryptedValue( globalAttributes.GetValue( GLOBAL_APPID_KEY ) );
                var tenantId = GetDecryptedValue( globalAttributes.GetValue( GLOBAL_TENANTID_KEY ) );
                var appSecret = GetDecryptedValue( globalAttributes.GetValue( GLOBAL_APPSECRET_KEY ) );
                if ( string.IsNullOrWhiteSpace( applicationId ) || string.IsNullOrWhiteSpace( tenantId ) || string.IsNullOrWhiteSpace( appSecret ) )
                {
                    return;
                }
                else
                {
                    oauthCreds = GetOauthCreds( applicationId, tenantId, appSecret, result );
                    if ( oauthCreds == null )
                    {
                        return;
                    }
                }

                var order = parms[ORDER];
                var daysBack = parms[DAYS_BACK].AsIntegerOrNull();
                var daysForward = parms[DAYS_FORWARD].AsIntegerOrNull();
                var startDate = now.Date;
                var endDate = now.Date.AddDays( 8 ).AddMilliseconds( -1 );
                if ( daysBack.HasValue )
                {
                    startDate = startDate.AddDays( -daysBack.Value );
                }
                if ( daysForward.HasValue )
                {
                    endDate = now.Date.AddDays( daysForward.Value + 1 ).AddMilliseconds( -1 );
                }

                var calendarItems = new List<CalendarItemResult>();
                var service = new ExchangeService();

                try
                {
                    service.Credentials = oauthCreds;

                    //Impersonate the mailbox we want to access.
                    service.ImpersonatedUserId = new ImpersonatedUserId( ConnectingIdType.SmtpAddress, impersonate );
                    service.TraceEnabled = false;
                    service.Url = new Uri( EWS_SERVER_URL );

                    var folderId = new FolderId( WellKnownFolderName.Calendar, mailbox );
                    CalendarView calView = new CalendarView( startDate, endDate );
                    calView.PropertySet = new PropertySet( PropertySet.IdOnly );
                    var addlPropSet = new PropertySet(
                                                                AppointmentSchema.Subject,
                                                                AppointmentSchema.Start,
                                                                AppointmentSchema.End,
                                                                AppointmentSchema.Location,
                                                                AppointmentSchema.Body,
                                                                AppointmentSchema.TextBody,
                                                                AppointmentSchema.IsRecurring,
                                                                AppointmentSchema.AppointmentType,
                                                                AppointmentSchema.DisplayTo,
                                                                AppointmentSchema.DisplayCc
                                                            );
                    var appointments = service.FindAppointments( folderId, calView );
                    if ( appointments.Items.Count > 0 )
                    {
                        service.LoadPropertiesForItems( appointments.Items, addlPropSet );
                        calendarItems.AddRange( appointments.Where( a => a.AppointmentType != AppointmentType.RecurringMaster )
                                                            .OrderBy( a => a.Start )
                                                            .Select( a => new CalendarItemResult
                                                            {
                                                                // Calendar content comes from outside Rock, so encode text and sanitize the HTML body.
                                                                Subject = a.Subject.EncodeHtml(),
                                                                Body = ( ( string ) a.Body ).SanitizeHtml( false ),
                                                                TextBody = ( ( string ) a.TextBody ).EncodeHtml(),
                                                                Start = a.Start,
                                                                End = a.End,
                                                                Location = a.Location.EncodeHtml(),
                                                                DisplayTo = a.DisplayTo.EncodeHtml(),
                                                                DisplayCc = a.DisplayCc.EncodeHtml(),
                                                                IsRecurring = a.IsRecurring
                                                            } ) );
                    }
                }
                catch ( Exception ex )
                {
                    ExceptionLogService.LogException( ex, HttpContext.Current );
                    result.Write( GENERIC_ERROR_MESSAGE );
                    return;
                }
                if ( calendarItems.Count() == 0 )
                {
                    return;
                }

                if ( order.ToLower() == "desc" )
                {
                    calendarItems = calendarItems.OrderByDescending( ci => ci.Start ).ToList();
                }

                var mergeFields = context.GetMergeFields();
                mergeFields.Add( "CalendarItems", calendarItems );

                var results = _blockMarkup.ToString().ResolveMergeFields( mergeFields, _enabledSecurityCommands );
                result.Write( results.Trim() );
                base.OnRender( context, result );
            }
        }

        private OAuthCredentials GetOauthCreds( string applicationId, string tenantId, string secret, TextWriter result )
        {
            try
            {
                var cca = GetConfidentialClient( applicationId, tenantId, secret );

                // The permission scope required for EWS access
                var ewsScopes = new string[] { "https://outlook.office365.com/.default" };

                //Make the token request (served from MSAL's token cache while the token is still valid)
                var authResult = cca.AcquireTokenForClient( ewsScopes ).ExecuteAsync().Result;

                var oauthCreds = new OAuthCredentials( authResult.AccessToken );
                return oauthCreds;
            }
            catch ( Exception ex )
            {
                ExceptionLogService.LogException( ex, HttpContext.Current );
                result.Write( GENERIC_ERROR_MESSAGE );
                return null;
            }
        }

        /// <summary>
        /// Gets a confidential client for the credentials, reusing the previous one when the credentials have not changed.
        /// </summary>
        private static IConfidentialClientApplication GetConfidentialClient( string applicationId, string tenantId, string secret )
        {
            var clientKey = string.Join( "|", applicationId, tenantId, secret );

            lock ( _clientLock )
            {
                if ( _cachedClient == null || _cachedClientKey != clientKey )
                {
                    // Using Microsoft.Identity.Client 4.22.0
                    _cachedClient = ConfidentialClientApplicationBuilder
                        .Create( applicationId )
                        .WithClientSecret( secret )
                        .WithTenantId( tenantId )
                        .Build();
                    _cachedClientKey = clientKey;
                }

                return _cachedClient;
            }
        }

        /// <summary>
        /// Decrypts a stored Encrypted Text value. Falls back to the stored value if it was not encrypted.
        /// </summary>
        private static string GetDecryptedValue( string storedValue )
        {
            if ( string.IsNullOrWhiteSpace( storedValue ) )
            {
                return string.Empty;
            }

            var decryptedValue = Encryption.DecryptString( storedValue );
            return string.IsNullOrWhiteSpace( decryptedValue ) ? storedValue : decryptedValue;
        }

        /// <summary>
        /// Gets the mailboxes an administrator has allowed the shortcode to read or impersonate.
        /// </summary>
        private static HashSet<string> GetAllowedMailboxes()
        {
            var allowedValue = GlobalAttributesCache.Get().GetValue( GLOBAL_ALLOWED_MAILBOXES_KEY ) ?? string.Empty;

            return new HashSet<string>(
                allowedValue.Split( new[] { ',', ';', '|', '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries )
                    .Select( m => m.Trim() )
                    .Where( m => m.IsNotNullOrWhiteSpace() ),
                StringComparer.OrdinalIgnoreCase );
        }

        #region ILavaSecured

        /// <inheritdoc/>
        public string RequiredPermissionKey
        {
            get
            {
                return LAVA_COMMAND;
            }
        }

        #endregion

        /// <summary>
        /// Parses the markup.
        /// </summary>
        /// <param name="markup">The markup.</param>
        /// <param name="context">The context.</param>
        /// <returns></returns>
        private Dictionary<string, string> ParseMarkup( string markup, ILavaRenderContext context )
        {
            // first run lava across the inputted markup
            var internalMergeFields = context.GetMergeFields();

            var resolvedMarkup = markup.ResolveMergeFields( internalMergeFields, _enabledSecurityCommands );

            var parms = new Dictionary<string, string>();
            parms.Add( CALENDAR_MAILBOX, "" );
            parms.Add( IMPERSONATE, "" );
            parms.Add( ORDER, "" );
            parms.Add( DAYS_BACK, "0" );
            parms.Add( DAYS_FORWARD, "7" );

            var markupItems = Regex.Matches( resolvedMarkup, @"(\S*?:'[^']+')" )
                .Cast<Match>()
                .Select( m => m.Value )
                .ToList();

            foreach ( var item in markupItems )
            {
                var itemParts = item.ToString().Split( new char[] { ':' }, 2 );
                if ( itemParts.Length > 1 )
                {
                    parms.AddOrReplace( itemParts[0].Trim().ToLower(), itemParts[1].Trim().Substring( 1, itemParts[1].Length - 2 ) );
                }
            }
            return parms;
        }

        private class CalendarItemResult : Model<CalendarItemResult>
        {
            [LavaVisible]
            public string Subject { get; set; }

            [LavaVisible]
            public string Body { get; set; }

            [LavaVisible]
            public string TextBody { get; set; }

            [LavaVisible]
            public DateTime Start { get; set; }

            [LavaVisible]
            public DateTime End { get; set; }

            [LavaVisible]
            public string Location { get; set; }

            [LavaVisible]
            public string DisplayTo { get; set; }

            [LavaVisible]
            public string DisplayCc { get; set; }

            [LavaVisible]
            public bool IsRecurring { get; set; }
        }
    }
}
