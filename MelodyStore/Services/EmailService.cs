using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace MelodyStore.Services;

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "noreply@melody.local";
}

public sealed record EmailDeliveryResult(bool IsDemo, string? DemoCode);

public sealed class EmailService(IOptions<SmtpOptions> options, IWebHostEnvironment environment)
{
    public async Task<EmailDeliveryResult> SendResetCodeAsync(string recipient, string code)
    {
        var settings = options.Value;
        if (!string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.Username))
        {
            using var message = new MailMessage(settings.From, recipient, "Код восстановления Melody", $"Код: {code}. Он действует 10 минут.");
            using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl, Credentials = new NetworkCredential(settings.Username, settings.Password) };
            await client.SendMailAsync(message);
            return new(false, null);
        }

        var directory = Path.Combine(environment.ContentRootPath, "App_Data", "Mailbox");
        Directory.CreateDirectory(directory);
        var safeName = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
        await File.WriteAllTextAsync(Path.Combine(directory, $"reset-{safeName}.txt"), $"Кому: {recipient}\nКод: {code}\nСрок: 10 минут");
        return new(true, code);
    }
}
