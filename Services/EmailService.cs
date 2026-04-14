using System.Net;
using System.Net.Mail;

namespace ErpPilAndinaWeb.Services
{
    public class EmailService
    {
        private readonly IConfiguration _config;

        public EmailService(IConfiguration config)
        {
            _config = config;
        }

        public async Task EnviarCodigo2FAAsync(string destinatario, string nombreUsuario, string codigo)
        {
            var settings = _config.GetSection("EmailSettings");

            string html = $@"
            <div style='font-family:Arial,sans-serif;max-width:480px;margin:auto;
                         border:1px solid #e0e0e0;border-radius:8px;overflow:hidden;'>
                <div style='background:#003087;padding:20px;text-align:center;'>
                    <h2 style='color:white;margin:0;'>ERP PIL Andina</h2>
                    <p style='color:#a0c4ff;margin:4px 0 0;font-size:13px;'>
                        Sistema de Gestión Integral
                    </p>
                </div>
                <div style='padding:30px;'>
                    <p style='color:#333;'>Hola <strong>{nombreUsuario}</strong>,</p>
                    <p style='color:#555;'>Tu código de verificación para iniciar sesión es:</p>
                    <div style='background:#f4f7ff;border:2px dashed #003087;border-radius:8px;
                                padding:20px;text-align:center;margin:20px 0;'>
                        <span style='font-size:36px;font-weight:bold;letter-spacing:10px;
                                     color:#003087;'>{codigo}</span>
                    </div>
                    <p style='color:#888;font-size:13px;'>
                        ⏱ Este código expira en <strong>5 minutos</strong>.
                    </p>
                    <p style='color:#888;font-size:13px;'>
                        Si no solicitaste este código, ignora este mensaje.
                    </p>
                </div>
                <div style='background:#f9f9f9;padding:12px;text-align:center;
                             border-top:1px solid #e0e0e0;'>
                    <p style='color:#aaa;font-size:11px;margin:0;'>
                        PIL Andina S.A. · Sistema ERP Interno
                    </p>
                </div>
            </div>";

            using var client = new SmtpClient(settings["SmtpHost"])
            {
                Port = int.Parse(settings["SmtpPort"]!),
                Credentials = new NetworkCredential(
                    settings["SenderEmail"],
                    settings["AppPassword"]
                ),
                EnableSsl = bool.Parse(settings["UseSsl"]!)
            };

            var mensaje = new MailMessage
            {
                From = new MailAddress(
                    settings["SenderEmail"]!,
                    settings["SenderName"]
                ),
                Subject = $"Código de verificación ERP PIL Andina: {codigo}",
                Body = html,
                IsBodyHtml = true
            };

            mensaje.To.Add(destinatario);

            await client.SendMailAsync(mensaje);
        }
    }
}
