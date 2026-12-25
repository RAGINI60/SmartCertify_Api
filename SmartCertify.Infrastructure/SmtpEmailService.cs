using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Microsoft.Extensions.Configuration;
using SmartCertify.Application.Interfaces;

public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _config;
    public SmtpEmailService(IConfiguration config) => _config = config;

    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        var s = _config.GetSection("EmailSettings");

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(s["From"]));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = htmlBody };

        using var client = new SmtpClient();
        await client.ConnectAsync(s["Host"], int.Parse(s["Port"]!), SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(s["Username"], s["Password"]);
        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}
