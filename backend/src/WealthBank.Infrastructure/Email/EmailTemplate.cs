using System.Net;

namespace WealthBank.Infrastructure.Email;

/// <summary>
/// The one place every outgoing email's HTML gets built - every call site
/// passes plain text/a plain link, never hand-rolled markup, so all emails
/// share one professional, on-brand look (frontend/tailwind.config.js's
/// "brand" navy/blue palette) instead of each notification inventing its
/// own bare &lt;p&gt; tags. Table-based layout + inline styles throughout:
/// the only markup pattern that renders consistently across Gmail, Outlook
/// and other mail clients, none of which reliably support a &lt;style&gt; block.
/// </summary>
public static class EmailTemplate
{
    private const string Navy = "#0a2540";
    private const string Accent = "#1a53e6";
    private const string TextBody = "#334155";
    private const string TextMuted = "#94a3b8";
    private const string Border = "#e2e8f0";

    /// <param name="heading">Short, specific heading - the one line a reader skims first.</param>
    /// <param name="bodyHtml">Already-escaped/trusted inner HTML (plain &lt;p&gt; paragraphs), no outer wrapper.</param>
    /// <param name="cta">Optional button - (label, absolute URL). Omitted for emails with nothing to click through to.</param>
    public static string Build(string heading, string bodyHtml, (string Label, string Url)? cta = null)
    {
        var ctaHtml = cta is null
            ? string.Empty
            : $$"""
                <tr>
                  <td style="padding: 8px 0 8px;">
                    <table role="presentation" cellpadding="0" cellspacing="0" border="0">
                      <tr>
                        <td style="border-radius: 8px; background-color: {{Accent}};">
                          <a href="{{WebUtility.HtmlEncode(cta.Value.Url)}}"
                             style="display: inline-block; padding: 12px 28px; font-size: 15px; font-weight: 600;
                                    color: #ffffff; text-decoration: none; border-radius: 8px;">
                            {{WebUtility.HtmlEncode(cta.Value.Label)}}
                          </a>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
                """;

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{{WebUtility.HtmlEncode(heading)}}</title>
            </head>
            <body style="margin: 0; padding: 0; background-color: #f1f5f9; font-family: 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color: #f1f5f9; padding: 32px 16px;">
                <tr>
                  <td align="center">
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width: 560px; background-color: #ffffff; border-radius: 12px; overflow: hidden; border: 1px solid {{Border}};">
                      <tr>
                        <td style="background-color: {{Navy}}; padding: 24px 32px;">
                          <span style="font-size: 20px; font-weight: 700; color: #ffffff; letter-spacing: 0.2px;">WealthBank</span>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding: 32px;">
                          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                            <tr>
                              <td style="font-size: 19px; font-weight: 700; color: {{Navy}}; padding-bottom: 16px;">
                                {{WebUtility.HtmlEncode(heading)}}
                              </td>
                            </tr>
                            <tr>
                              <td style="font-size: 15px; line-height: 1.6; color: {{TextBody}};">
                                {{bodyHtml}}
                              </td>
                            </tr>
                            {{ctaHtml}}
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding: 20px 32px; border-top: 1px solid {{Border}};">
                          <p style="margin: 0; font-size: 12px; color: {{TextMuted}};">
                            This is an automated message from WealthBank. Please do not reply to this email.
                          </p>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }
}
