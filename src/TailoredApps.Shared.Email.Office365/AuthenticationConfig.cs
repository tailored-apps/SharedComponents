// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT License.
using System;
using System.Globalization;
using Microsoft.Identity.Web;

namespace TailoredApps.Shared.Email.Office365;

/// <summary>
/// Description of the configuration of an AzureAD public client application (desktop/mobile application). This should
/// match the application registration done in the Azure portal
/// </summary>
public class AuthenticationConfig
{
    /// <summary>The configuration key used to bind this section from application settings.</summary>
    public static string ConfigurationKey => "Mail:Providers:Office365";
    /// <summary>
    /// instance of Azure AD, for example public Azure or a Sovereign cloud (Azure China, Germany, US government, etc ...)
    /// </summary>
    public string Instance { get; set; } = "https://login.microsoftonline.com/{0}";

    /// <summary>
    /// Graph API endpoint, could be public Azure (default) or a Sovereign cloud (US government, etc ...)
    /// </summary>
    public string ApiUrl { get; set; } = "https://graph.microsoft.com/";

    /// <summary>
    /// The Tenant is:
    /// - either the tenant ID of the Azure AD tenant in which this application is registered (a guid)
    /// or a domain name associated with the tenant
    /// - or 'organizations' (for a multi-tenant application)
    /// </summary>
    public string? Tenant { get; set; }

    /// <summary>
    /// Guid used by the application to uniquely identify itself to Azure AD
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// MailBox
    /// </summary>
    public string? MailBox { get; set; }



    /// <summary>
    /// URL of the authority
    /// </summary>
    public string Authority
    {
        get
        {
            return String.Format(CultureInfo.InvariantCulture, Instance, Tenant);
        }
    }

    /// <summary>
    /// Client secret (application password)
    /// </summary>
    /// <remarks>Daemon applications can authenticate with AAD through two mechanisms: ClientSecret
    /// (which is a kind of application password: this property)
    /// or a certificate previously shared with AzureAD during the application registration 
    /// (and identified by the Certificate property belows)
    /// </remarks>
    public string? ClientSecret { get; set; }

    /// <summary>
    /// The description of the certificate to be used to authenticate your application.
    /// </summary>
    /// <remarks>Daemon applications can authenticate with AAD through two mechanisms: ClientSecret
    /// (which is a kind of application password: the property above)
    /// or a certificate previously shared with AzureAD during the application registration 
    /// (and identified by this CertificateDescription)
    /// </remarks>
    public CertificateDescription? Certificate { get; set; }

    /// <summary>
    /// Whether the IMAP connection requires the revocation status of the server certificate to be checked.
    /// The default is <c>true</c>.
    /// </summary>
    /// <remarks>Turn it off only where an antivirus or a corporate proxy re-signs the connection with a certificate
    /// that has no revocation list: the connection is otherwise refused. The certificate chain and the host name
    /// are verified either way.
    /// </remarks>
    public bool CheckCertificateRevocation { get; set; } = true;


}

