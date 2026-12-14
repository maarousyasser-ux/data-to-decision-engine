using System.Net;
using System.Net.Mail;
using DataToDecision.Web.Options;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Services.Email;

public class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Empty: messages are written to {storage}/temp/mail instead of being sent.</summary>
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "no-reply@datatodecision.local";
}

public interface IAppEmailSender
{
    Task SendLinkAsync(string to, string subject, string text, string link, CancellationToken ct = default);
}

public class EmailSender : IAppEmailSender
{
    private readonly EmailOptions _options;
    private readonly string _outbox;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(IOptions<EmailOptions> options, IOptions<StorageOptions> storage, IWebHostEnvironment env, ILogger<EmailSender> logger)
    {
        _options = options.Value;
        _outbox = Path.GetFullPath(Path.Combine(env.ContentRootPath, storage.Value.RootPath, "temp", "mail"));
        _logger = logger;
    }

    public async Task SendLinkAsync(string to, string subject, string text, string link, CancellationToken ct = default)
    {
        var body = $"{text}\n\n{link}\n\nThis link expires in 2 hours. If you did not ask for it, ignore this message.";
        try
        {
            if (string.IsNullOrEmpty(_options.SmtpHost))
            {
                Directory.CreateDirectory(_outbox);
                var file = Path.Combine(_outbox, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.txt");
                await File.WriteAllTextAsync(file, $"To: {to}\nSubject: {subject}\n\n{body}\n", ct);
                _logger.LogInformation("E-mail written to the local outbox: {File}", file);
                return;
            }

            using var client = new SmtpClient(_options.SmtpHost, _options.SmtpPort)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(_options.UserName, _options.Password),
            };
            await client.SendMailAsync(new MailMessage(_options.From, to, subject, body), ct);
        }
        catch (Exception ex) when (ex is SmtpException or IOException or UnauthorizedAccessException)
        {
            // The answer to the visitor must stay the same whether or not the message left.
            _logger.LogError(ex, "Could not send an e-mail ({Subject})", subject);
        }
    }
}
