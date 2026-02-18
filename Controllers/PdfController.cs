using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf.IO;
using PdfSharpCore.Pdf.IO.enums;

namespace api.Controllers;

public record PdfRequest(string Id, string Token);

public class PdfController(IMemoryCache memoryCache) : BaseApiController
{
    [HttpPost("render")]
    public async Task<IActionResult> StreamWatermarkedPdf(PdfRequest request)
    {
        
        // Validate token and retrieve the key
        if (!memoryCache.TryGetValue(request.Token, out string base64Key))
            return Unauthorized(); 
        
        
        
        // Open original PDF
        string pdfPath = Path.Combine("pdfs", $"{request.Id}.pdf");
        string watermark = $"Individual use only - demo@example.com";

        if (!System.IO.File.Exists(pdfPath))
            return NotFound();
        
        using var input = System.IO.File.OpenRead(pdfPath);
        var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify, PdfReadAccuracy.Moderate);

        foreach (var page in document.Pages)
        {
            var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Prepend);

            var font = new XFont("Arial", 40, XFontStyle.Bold);
            var brush = new XSolidBrush(XColor.FromArgb(25, 255, 0, 0));

            gfx.TranslateTransform(page.Width / 2, page.Height / 2);
            gfx.RotateTransform(-45);
            gfx.DrawString(watermark, font, brush,
                new XPoint(0, 0), XStringFormats.Center);
        }

        // Stream the PDF
        var stream = new MemoryStream();
        document.Save(stream, false);
        stream.Position = 0;
        
        var key = Convert.FromBase64String(base64Key);


        // Encrypt PDF with AES-GCM
        var encryptedStream = new MemoryStream();
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            aes.Mode = CipherMode.CBC; // or GCM if available
            aes.Padding = PaddingMode.PKCS7;
            aes.GenerateIV();
            encryptedStream.Write(aes.IV, 0, 16);

            using (var cryptoStream = new CryptoStream(
                       encryptedStream,
                       aes.CreateEncryptor(),
                       CryptoStreamMode.Write))
            {
                await stream.CopyToAsync(cryptoStream);
                cryptoStream.FlushFinalBlock();
            }
        }

        // encryptedStream.Position = 0;

        return File(encryptedStream.ToArray(), "application/octet-stream");    
    }
    
    [HttpGet("authorize")]
    public IActionResult AuthorizePdf()
    {
        // Generate a random symmetric key for this session
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)); // 256-bit AES
        var token = Guid.NewGuid().ToString(); // ephemeral token

        // Store mapping token -> key (e.g., in-memory cache, 1 min expiry)
        memoryCache.Set(token, key, TimeSpan.FromMinutes(1));

        return Ok(new
        {
            token,
            key
        });
    }


}