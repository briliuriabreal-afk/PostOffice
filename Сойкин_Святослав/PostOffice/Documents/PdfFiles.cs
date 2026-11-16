using System.IO;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace PostOffice.Documents;

// Квитанции и отчёты сохраняются рядом с приложением.
// Повторная выдача не заменяет файл, который уже выдали или открыли для просмотра.
public static class PdfFiles
{
    public static string Save(IDocument document, string folderName, string fileName) {
        var folder = Path.Combine(AppContext.BaseDirectory, "App_Files", folderName);
        var data = document.GeneratePdf();

        try {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"{fileName}.pdf");
            var copy = 2;
            while (File.Exists(path)) {
                path = Path.Combine(folder, $"{fileName}_{copy}.pdf");
                copy++;
            } // while

            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(data);
            return path;
        } // try

        catch (Exception ex) {
            if (ex is UnauthorizedAccessException) {
                throw new IOException($"Нет прав на запись в папку {folder}");
            } // if

            if (ex is IOException) {
                throw new IOException($"Не удалось записать PDF в папку {folder}. {ex.Message}");
            } // if

            throw;
        } // try-catch
    } // Save

} // class PdfFiles
