using System.IO;
using System.Windows;
using System.Windows.Input;
using DataLayer.Models.Dto;
using PostOffice.Documents;
using PostOffice.Infrastructure;
using PostOffice.Models;
using PostOffice.Views;

namespace PostOffice.ViewModels;

// Исполнители команд главного окна: вход и учётная запись, служебные данные,
// запросы, справка, отчёт о доставке. Запросы «на текущий момент» выполняются
// на сегодняшнюю дату. Операции отделения и подписки - в MainWindowViewModel.Operations.cs
public partial class MainWindowViewModel
{
    // сегодняшняя дата для запросов «на текущий момент»
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    #region Вход, регистрация, пароль, выход

    private void LoginExec(object obj) {
        var loginWindow = new LoginWindow { Owner = Application.Current.MainWindow };
        if (loginWindow.ShowDialog() != true) {
            return;
        } // if

        var (roles, message) = _operations.CheckLogin(loginWindow.Login, loginWindow.Password);
        if (message != null) {
            Utils.Fail(message);
            return;
        } // if

        SignIn(roles);
    } // LoginExec


    // гость регистрируется подписчиком и сразу входит под своей учётной записью
    private void RegisterExec(object obj) {
        var card = new ClientCard();
        var streets = _catalog.Streets();

        // после отказа окно открывается снова с тем, что уже введено
        string? message;
        do {
            var clientWindow = new ClientWindow("Регистрация подписчика", card, streets) {
                Owner = Application.Current.MainWindow
            };
            if (clientWindow.ShowDialog() != true) {
                return;
            } // if

            message = _operations.RegisterSubscriber(card.Passport, card.Surname, card.Name, card.Patronymic,
                card.HouseId!.Value, card.Flat, card.Login, card.Password).Message;
            if (message != null) {
                Utils.Fail(message);
            } // if
        } while (message != null);

        var (roles, loginMessage) = _operations.CheckLogin(card.Login!, card.Password!);
        if (loginMessage != null) {
            Utils.Fail(loginMessage);
            return;
        } // if

        SignIn(roles);
        Utils.Info($"Регистрация выполнена, вы вошли как {UserName}. Подписку оформляет оператор " +
                   "отделения, а ваши подписки и их история видны на вкладке «Мои подписки»");
    } // RegisterExec


    private void ChangePasswordExec(object obj) {
        var passwordWindow = new PasswordWindow { Owner = Application.Current.MainWindow };
        if (passwordWindow.ShowDialog() != true) {
            return;
        } // if

        var message = _operations.ChangePassword(_roles[0].Login, passwordWindow.OldPassword,
            passwordWindow.NewPassword);
        if (message != null) {
            Utils.Fail(message);
            return;
        } // if

        Status = "Пароль изменён";
        Utils.Info("Пароль изменён. При следующем входе используйте новый пароль");
    } // ChangePasswordExec


    private void LogoutExec(object obj) => Logout();


    private void Logout() {
        SetRoles([]);
        UserName = "гость";
        SelectedPublication = null;

        SelectedSubscription = null;
        SelectedSubscriber = null;
        MySubscriptions = [];
        Subscribers = [];
        Postmen = [];
        Districts = [];
        MyHouses = [];
        ClearResults();
        QueryIndex = 0;
        DistrictsTabIndex = 0;

        TbcSelectedIndex = 0;
        Status = "Выполнен выход из учётной записи";
    } // Logout


    // вход с ролями учётной записи: данные вкладок и вкладка главной роли -
    // оператора, затем почтальона, затем подписчика
    private void SignIn(List<AccountRole> roles) {
        SetRoles(roles);
        UserName = $"{roles[0].ShortName} ({string.Join(", ", roles.Select(role => role.Role))})";
        LoadUserData();

        if (IsOperator) {
            TbcSelectedIndex = 2;
            DistrictsTabIndex = 0;
        } else if (IsPostman) {
            TbcSelectedIndex = 3;
            DistrictsTabIndex = 2;
        } else {
            TbcSelectedIndex = 1;
        } // if

        Status = $"Выполнен вход: {UserName}";
    } // SignIn


    // роли пользователя меняют доступность вкладок и команд
    private void SetRoles(List<AccountRole> roles) {
        _roles = roles;

        OnPropertyChanged(nameof(IsGuest));
        OnPropertyChanged(nameof(IsSubscriber));
        OnPropertyChanged(nameof(IsPostman));
        OnPropertyChanged(nameof(IsOperator));
        OnPropertyChanged(nameof(IsManager));
        OnPropertyChanged(nameof(CanSeeDistricts));
        CommandManager.InvalidateRequerySuggested();
    } // SetRoles


    // данные вкладок, доступных ролям пользователя; вызывается при входе
    // и после каждой операции, изменившей данные
    private void LoadUserData() {
        SelectedSubscriber = null;
        SelectedSubscription = null;
        ClearResults();
        Publications = _catalog.Publications();

        if (IsSubscriber) {
            MySubscriptions = _queries.SubscriberHistory(SubscriberId, Today);
        } // if

        if (IsPostman) {
            MyHouses = _queries.PostmanHouses(PostmanId);
        } // if

        if (IsOperator) {
            Subscribers = _queries.Subscribers();
            Postmen = _queries.WorkingPostmen();
            Districts = _queries.Districts();
        } // if
    } // LoadUserData


    // В другом окне могли уволить почтальона или добавить человеку вторую роль.
    private bool CheckRoles() {
        if (IsGuest) {
            return true;
        } // if

        var roles = _operations.AccountRoles(_roles[0].PersonId, _roles[0].Login);
        if (roles.Count == _roles.Count && roles.All(role => _roles.Contains(role))) {
            return true;
        } // if

        Logout();
        Status = "Права изменились. Выполните вход заново";
        return false;
    } // CheckRoles


    private void RefreshExec(object obj) {
        if (!CheckRoles()) {
            Publications = _catalog.Publications();
            return;
        } // if

        LoadUserData();
        Status = IsOperator ? "Данные обновлены. Запросы и справку можно выполнить заново" : "Данные обновлены";
    } // RefreshExec


    // Результаты относятся к прежним данным или к предыдущему пользователю.
    private void ClearResults() {
        Array.Clear(_queryCaptions);
        OnPropertyChanged(nameof(QueryCaption));
        Query1Rows = [];
        Query2Rows = [];
        Query3Rows = [];
        Query4Result = "";
        Query5Rows = [];
        Query6Rows = [];

        SummaryCaption = _emptySummary;
        CurrentSummary = null;
    } // ClearResults

    #endregion


    #region Вернуть исходные данные

    private void RegenerateExec(object obj) {
        if (!IsManager || !CheckRoles()) {
            return;
        } // if

        if (!Utils.Confirm("Вернуть исходные данные для всех пользователей? Будут потеряны все изменения, " +
                           "включая новые подписки, клиентов, сотрудников, цены и пароли.", MessageBoxResult.No)) {
            return;
        } // if

        // скрипты заполнения и триггеров копируются в папку Scripts рядом с приложением
        _service.ResetData(Path.Combine(AppContext.BaseDirectory, "Scripts"));

        Logout();
        Publications = _catalog.Publications();
        Status = "Данные базы возвращены к исходным. Выполните вход заново";
    } // RegenerateExec

    #endregion


    #region Запрос 1. Экземпляры всех изданий

    private void Query1Exec(object obj) {
        var date = Today;
        Query1Rows = _queries.PublicationsCopies(date);

        var caption = $"Запрос 1. Наименование и количество экземпляров всех изданий на {date:dd.MM.yyyy}";
        var copies = Query1Rows.Sum(row => row.Copies);
        ShowQuery(0, caption, $"Изданий в каталоге: {Query1Rows.Count:n0}, экземпляров к доставке: {copies:n0}");
    } // Query1Exec

    #endregion


    #region Запрос 2. Почтальон по адресу

    private void Query2Exec(object obj) {
        var inputWindow = new InputWindow("Запрос 2. Почтальон по адресу",
            new InputField("Адрес подписчика", _queries.Houses(), "Address")) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        var house = (HouseAddress)inputWindow.Values[0];
        Query2Rows = _queries.PostmanByAddress(house.Street, house.Building);

        var caption = $"Запрос 2. Почтальон, обслуживающий адрес {house.Address}";
        ShowQuery(1, caption, $"Запрос 2 выполнен: {house.Address}");
    } // Query2Exec

    #endregion


    #region Запрос 3. Газеты гражданина

    private void Query3Exec(object obj) {
        var inputWindow = new InputWindow("Запрос 3. Газеты гражданина",
            new InputField("Фамилия, имя, отчество", _queries.Citizens(), "FullName")) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        ShowCitizenNewspapers((Citizen)inputWindow.Values[0], Today);
    } // Query3Exec


    private void ShowCitizenNewspapers(Citizen citizen, DateOnly date) {
        Query3Rows = _queries.CitizenNewspapers(citizen.Surname, citizen.Name, citizen.Patronymic, date);

        var caption = $"Запрос 3. Газеты, которые выписывает {citizen.FullName}, на {date:dd.MM.yyyy}";
        var publications = Query3Rows.Select(row => row.PubIndex).Distinct().Count();
        var copies = Query3Rows.Sum(row => row.Copies);
        ShowQuery(2, caption, $"Газетных изданий: {publications:n0}, экземпляров: {copies:n0}");
    } // ShowCitizenNewspapers

    #endregion


    #region Запрос 4. Число работающих почтальонов

    private void Query4Exec(object obj) {
        Query4Result = $"{_queries.WorkingPostmenCount():n0}";

        var caption = "Запрос 4. Сколько почтальонов работает в почтовом отделении";
        ShowQuery(3, caption, $"Запрос 4 выполнен, работает почтальонов: {Query4Result}");
    } // Query4Exec

    #endregion


    #region Запрос 5. Участок с максимумом экземпляров

    private void Query5Exec(object obj) {
        var date = Today;
        Query5Rows = _queries.MaxCopiesDistricts(date);

        var caption = $"Запрос 5. Участки с максимальным количеством экземпляров на {date:dd.MM.yyyy}";
        var status = Query5Rows.Count == 0
            ? "На эту дату нет изданий для доставки"
            : $"Участков: {Query5Rows.Count:n0}, экземпляров на каждом: {Query5Rows[0].Copies:n0}";
        ShowQuery(4, caption, status);
    } // Query5Exec

    #endregion


    #region Запрос 6. Средний срок подписки по изданиям

    private void Query6Exec(object obj) {
        Query6Rows = _queries.AverageTermByPublication();

        var caption = "Запрос 6. Средний срок подписки по каждому изданию за всё время, месяцев";
        ShowQuery(5, caption, $"Запрос 6 выполнен, изданий: {Query6Rows.Count:n0}");
    } // Query6Exec


    // открыть вкладку запросов на результате запроса
    private void ShowQuery(int queryIndex, string caption, string status) {
        _queryCaptions[queryIndex] = caption;
        if (QueryIndex == queryIndex) {
            OnPropertyChanged(nameof(QueryCaption));
        } else {
            QueryIndex = queryIndex;
        } // if
        TbcSelectedIndex = 4;
        Status = status;
    } // ShowQuery

    #endregion


    #region Справка

    private void SummaryExec(object obj) {
        var date = Today;
        CurrentSummary = _queries.SubscriptionsSummary(date.Year);
        SummaryCaption = $"Справка на {date:dd.MM.yyyy}: подписки, оформленные в {date.Year} году";

        TbcSelectedIndex = 5;
        Status = "Справка сформирована";
    } // SummaryExec

    #endregion


    #region Отчёт о доставке

    // отчёт строится на сегодня и сохраняется файлом PDF; в имени файла - дата отчёта
    private void ReportExec(object obj) {
        var date = Today;
        var (lines, totals) = _queries.DeliveryReport(date);
        var report = new DeliveryReportDocument(date, lines, totals);
        string path;

        try {
            path = PdfFiles.Save(report, "Reports", $"Delivery_{date:yyyy-MM-dd}");
        } // try

        catch (IOException ex) {
            Utils.Fail(ex.Message);
            return;
        } // try-catch

        Status = $"Отчёт о доставке сохранён: {Path.GetFileName(path)}";
        if (Utils.Confirm($"Отчёт о доставке на {date:dd.MM.yyyy} сохранён в файл\n{path}\n\nОткрыть его?")) {
            Utils.OpenFile(path);
        } // if
    } // ReportExec

    #endregion

} // class MainWindowViewModel
