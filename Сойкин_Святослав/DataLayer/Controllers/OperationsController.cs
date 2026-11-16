using System.Data;
using DataLayer.Infrastructure;
using DataLayer.Models.Dto;
using Microsoft.Data.SqlClient;

namespace DataLayer.Controllers;

// Операции через хранимые процедуры: вход, регистрация, учётные записи, оформление
// подписки, приём, передача участка, увольнение. Ошибку пользователя процедура
// возвращает фразой в выходном параметре @message и ничего не записывает:
// Message == null - операция выполнена
public class OperationsController(string connectionString)
{

    // Вход: роли учётной записи; работник-подписчик получает две роли
    public (List<AccountRole> Roles, string? Message) CheckLogin(string login, string password) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        using var command = Procedure("CheckLogin", connection);
        command.Parameters.AddWithValue("@login", login);
        AddHash(command, "@passwordHash", SavedLogin(login, connection), password);
        var message = AddMessage(command);

        var roles = ReadRoles(command);
        // выходной параметр доступен после закрытия выборки
        return (roles, message.Value as string);
    } // CheckLogin


    // Проверка текущих ролей при обновлении данных без хранения пароля в окне
    public List<AccountRole> AccountRoles(int personId, string login) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        var sql = """
            select
                PersonId
                , EmployeeId
                , SubscriberId
                , [Login]
                , ShortName
                , [Role]
            from
                ViewAccountRoles
            where
                PersonId = @personId
                and [Login] = @login
            """;

        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@personId", personId);
        command.Parameters.AddWithValue("@login", login);
        return ReadRoles(command);
    } // AccountRoles


    private static List<AccountRole> ReadRoles(SqlCommand command) {
        List<AccountRole> roles = [];
        using (var reader = command.ExecuteReader()) {
            while (reader.Read()) {
                roles.Add(new AccountRole(
                    reader.GetInt32(0),
                    reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    reader.IsDBNull(2) ? null : reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5)
                ));
            } // while
        } // using

        return roles;
    } // ReadRoles


    // Регистрация подписчика; каждый человек получает логин и хеш пароля
    public (int? SubscriberId, string? Message) RegisterSubscriber(string passport, string surname,
        string name, string? patronymic, int houseId, int? flat, string? login, string? password) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        using var command = Procedure("RegisterSubscriber", connection);
        command.Parameters.AddWithValue("@passport", PassportNumber.ForDatabase(passport, connection));
        command.Parameters.AddWithValue("@surname", surname);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@patronymic", (object?)patronymic ?? DBNull.Value);
        command.Parameters.AddWithValue("@houseId", houseId);
        command.Parameters.AddWithValue("@flat", (object?)flat ?? DBNull.Value);
        command.Parameters.AddWithValue("@login", (object?)login ?? DBNull.Value);
        AddHash(command, "@passwordHash", SavedLogin(login, connection), password);
        var subscriberId = AddId(command, "@subscriberId");
        var message = AddMessage(command);

        command.ExecuteNonQuery();
        // Прежняя версия процедуры при ошибке в анкете возвращала ФИО владельца паспорта.
        var error = message.Value as string;
        if (error != null && error.StartsWith("Паспорт ")) {
            error = "Проверьте паспорт и ФИО";
        } // if

        return (subscriberId.Value as int?, error);
    } // RegisterSubscriber


    // Смена пароля пользователем
    public string? ChangePassword(string login, string oldPassword, string newPassword) {
        if (oldPassword == newPassword) {
            return "Введены два одинаковых пароля. Пароль не изменён";
        } // if

        using var connection = new SqlConnection(connectionString);
        connection.Open();

        using var command = Procedure("ChangePassword", connection);
        command.Parameters.AddWithValue("@login", login);
        var savedLogin = SavedLogin(login, connection);
        AddHash(command, "@oldPasswordHash", savedLogin, oldPassword);
        AddHash(command, "@newPasswordHash", savedLogin, newPassword);
        var message = AddMessage(command);

        command.ExecuteNonQuery();
        return message.Value as string;
    } // ChangePassword


    // Оформление подписки; номер квитанции - номер подписки
    public (int? SubscriptionId, string? Message) CreateSubscription(SubscriberAddress subscriber,
        int operatorId, int publicationId, DateOnly dateStart, int duration, int copies, double expectedCost) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        // Сохраняем проверенные адрес и цену до конца оформления этой подписки.
        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);
        var sql = """
            select
                Address
            from
                ViewSubscribers
            where
                Id = @id
                and PersonId = @personId
                and Passport = @passport
            """;

        using var client = new SqlCommand(sql, connection, transaction);
        client.Parameters.AddWithValue("@id", subscriber.Id);
        client.Parameters.AddWithValue("@personId", subscriber.PersonId);
        client.Parameters.AddWithValue("@passport", subscriber.Passport);
        if (client.ExecuteScalar() is not string address) {
            return (null, "Клиент не найден. Выберите клиента заново");
        } // if

        if (address != subscriber.Address) {
            return (null, "Адрес клиента изменился. Проверьте адрес и оформите подписку заново");
        } // if

        using var check = Procedure("OrderCost", connection);
        check.Transaction = transaction;
        check.Parameters.AddWithValue("@publicationId", publicationId);
        check.Parameters.AddWithValue("@duration", duration);
        check.Parameters.AddWithValue("@copies", copies);

        if (check.ExecuteScalar() is not double cost) {
            return (null, "Издание не найдено");
        } // if

        if (!cost.Equals(expectedCost)) {
            return (null, $"Стоимость изменилась с {expectedCost:n2} до {cost:n2} руб. Оформите подписку заново");
        } // if

        using var command = Procedure("CreateSubscription", connection);
        command.Transaction = transaction;
        command.Parameters.AddWithValue("@subscriberId", subscriber.Id);
        command.Parameters.AddWithValue("@operatorId", operatorId);
        command.Parameters.AddWithValue("@publicationId", publicationId);
        command.Parameters.AddWithValue("@dateStart", dateStart.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@duration", duration);
        command.Parameters.AddWithValue("@copies", copies);
        var subscriptionId = AddId(command, "@subscriptionId");
        var message = AddMessage(command);

        command.ExecuteNonQuery();
        if (message.Value is string error) {
            return (null, error);
        } // if

        transaction.Commit();
        return (subscriptionId.Value as int?, null);
    } // CreateSubscription


    // Приём почтальона с выделением участка; логин null - у человека уже есть учётная запись
    public (int? EmployeeId, string? Message) HirePostman(string passport, string surname, string name,
        string? patronymic, string? login, string? password, District district) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        using var command = Procedure("HirePostman", connection);
        command.Parameters.AddWithValue("@passport", PassportNumber.ForDatabase(passport, connection));
        command.Parameters.AddWithValue("@surname", surname);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@patronymic", (object?)patronymic ?? DBNull.Value);
        command.Parameters.AddWithValue("@login", (object?)login ?? DBNull.Value);
        AddHash(command, "@passwordHash", SavedLogin(login, connection), password);
        command.Parameters.AddWithValue("@districtId", district.Id);
        var employeeId = AddId(command, "@employeeId");
        var message = AddMessage(command);

        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);
        var error = CheckDistrict(district, connection, transaction);
        if (error != null) {
            return (null, error);
        } // if

        command.Transaction = transaction;
        command.ExecuteNonQuery();
        if (message.Value is string errorText) {
            return (null, errorText);
        } // if

        transaction.Commit();
        return (employeeId.Value as int?, null);
    } // HirePostman


    // Передача участка работающему почтальону
    public string? ReassignDistrict(District district, int postmanId) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);
        var error = CheckDistrict(district, connection, transaction);
        if (error != null) {
            return error;
        } // if

        using var command = Procedure("ReassignDistrict", connection);
        command.Transaction = transaction;
        command.Parameters.AddWithValue("@districtId", district.Id);
        command.Parameters.AddWithValue("@postmanId", postmanId);
        var message = AddMessage(command);

        command.ExecuteNonQuery();
        if (message.Value is string errorText) {
            return errorText;
        } // if

        transaction.Commit();
        return null;
    } // ReassignDistrict


    // Пока открыто окно, другой заведующий мог передать этот участок.
    private static string? CheckDistrict(District district, SqlConnection connection, SqlTransaction transaction) {
        var sql = """
            select
                PostmanId
            from
                Districts
            where
                Id = @id
            """;

        using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@id", district.Id);
        if (command.ExecuteScalar() is not int postmanId) {
            return "Участок не найден";
        } // if

        return postmanId == district.PostmanId
            ? null
            : $"Участок № {district.Number} уже передали другому почтальону. Выберите участок заново";
    } // CheckDistrict


    // Увольнение почтальона с передачей его участков
    public string? FirePostman(PostmanLoad postman) {
        using var connection = new SqlConnection(connectionString);
        connection.Open();

        // До конца увольнения нельзя ни отнять у почтальона участок, ни добавить новый.
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        var sql = """
            select
                count(*)
            from
                Districts
            where
                PostmanId = @id
            """;

        using var check = new SqlCommand(sql, connection, transaction);
        check.Parameters.AddWithValue("@id", postman.Id);
        if (check.ExecuteScalar() is int count && count != postman.DistrictCount) {
            return $"Число участков изменилось с {postman.DistrictCount:n0} до {count}. Проверьте увольнение заново";
        } // if

        using var command = Procedure("FirePostman", connection);
        command.Transaction = transaction;
        command.Parameters.AddWithValue("@postmanId", postman.Id);
        var message = AddMessage(command);

        command.ExecuteNonQuery();
        if (message.Value is string errorText) {
            return errorText;
        } // if

        transaction.Commit();
        return null;
    } // FirePostman


    // SQL сравнивает логины без учёта регистра; хеш использует сохранённое написание
    private static string? SavedLogin(string? login, SqlConnection connection) {
        var sql = """
            select
                [Login]
            from
                People
            where
                [Login] = @login
            """;

        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@login", (object?)login ?? DBNull.Value);
        return command.ExecuteScalar() as string ?? login;
    } // SavedLogin


    // В SQL передаётся только готовый хеш, открытый пароль остаётся в приложении
    private static void AddHash(SqlCommand command, string name, string? login, string? password) {
        var hash = PasswordHasher.Compute(login, password);
        command.Parameters.Add(name, SqlDbType.VarBinary, 32).Value = (object?)hash ?? DBNull.Value;
    } // AddHash


    // команда вызова хранимой процедуры
    private static SqlCommand Procedure(string name, SqlConnection connection) =>
        new(name, connection) { CommandType = CommandType.StoredProcedure };


    // выходной параметр с причиной отказа
    private static SqlParameter AddMessage(SqlCommand command) {
        var message = command.Parameters.Add("@message", SqlDbType.NVarChar, 200);
        message.Direction = ParameterDirection.Output;
        return message;
    } // AddMessage


    // выходной параметр с номером созданной записи
    private static SqlParameter AddId(SqlCommand command, string name) {
        var id = command.Parameters.Add(name, SqlDbType.Int);
        id.Direction = ParameterDirection.Output;
        return id;
    } // AddId

} // class OperationsController
