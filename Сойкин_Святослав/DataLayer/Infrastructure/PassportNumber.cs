using Microsoft.Data.SqlClient;

namespace DataLayer.Infrastructure;

// Одинаковая запись паспорта при регистрации, поиске и приёме на работу.
public static class PassportNumber
{
    public static string Normalize(string value) {
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var digits = string.Concat(parts);
        if (digits.Length == 10 && digits.All(char.IsDigit)) {
            return $"{digits[..4]} {digits[4..]}";
        } // if

        return string.Join(" ", parts);
    } // Normalize


    // В прежней базе серия и номер могли быть записаны слитно или с лишними пробелами.
    internal static string ForDatabase(string value, SqlConnection connection) {
        var number = Normalize(value);
        var sql = """
            select
                Passport
            from
                People
            where
                replace(Passport, ' ', '') = @number
            """;

        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@number", number.Replace(" ", ""));
        using var reader = command.ExecuteReader();
        if (!reader.Read()) {
            return number;
        } // if

        var saved = reader.GetString(0);
        if (reader.Read()) {
            throw new InvalidDataException("В базе несколько записей с этим паспортом. Проверьте данные");
        } // if

        return saved;
    } // ForDatabase

} // class PassportNumber
