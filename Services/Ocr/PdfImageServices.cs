using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GestorDocumentosWorker.Services.Ocr
{
    public class PdfImageService
    {
        public async Task<List<string>> PdfToImagesAsync(string pdfPath)
        {
            var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(outputDir);

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "pdftoppm",
                    Arguments = $"-png \"{pdfPath}\" \"{outputDir}/page\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            await process.WaitForExitAsync();

            return Directory.GetFiles(outputDir, "page-*.png")
                            .OrderBy(f => f)
                            .ToList();
        }
    }
}
