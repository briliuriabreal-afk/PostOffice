using System.Globalization;
using System.IO;
using System.Windows;
using DataLayer.Infrastructure;
using DataLayer.Models;
using DataLayer.Models.Dto;
using PostOffice.Documents;
using PostOffice.Infrastructure;
using PostOffice.Models;
using PostOffice.Views;

namespace PostOffice.ViewModels;

// Исполнители операций отделения и подписки: приём, увольнение, передача участка,
// клиенты, подписка с квитанцией, каталог изданий. Причину отказа операция возвращает
// фразой: окно показывает её, и в базе ничего не меняется. Окна анкет после отказа
// открываются снова с уже введёнными значениями
public partial class MainWindowViewModel
{

    #region Принять почтальона на работу

    // сначала паспорт: человека, который уже есть в базе (например, подписчика),
    // анкета узнаёт - подставляет его ФИО и не просит логин, если учётная запись есть
    private void HirePostmanExec(object obj) {
        var inputWindow = new InputWindow("Приём почтальона на работу",
            new InputField("Серия и номер паспорта")) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        var card = new PostmanCard();

        try {
            card.Passport = (string)inputWindow.Values[0];
        } // try

        catch (InvalidDataException ex) {
            Utils.Fail(ex.Message);
            return;
        } // try-catch

        var person = _queries.PersonByPassport(card.Passport);
        if (person != null) {
            if (person.IsWorking) {
                Utils.Fail($"{person.Surname} {person.Name} уже работает в отделении");
                return;
            } // if

            card.Surname = person.Surname;
            card.Name = person.Name;
            card.Patronymic = person.Patronymic;
        } // if

        var districts = _queries.Districts();
        District district;
        int? employeeId;
        string? message;
        do {
            var postmanWindow = new PostmanWindow(card, districts, person) {
                Owner = Application.Current.MainWindow
            };
            if (postmanWindow.ShowDialog() != true) {
                return;
            } // if

            district = districts.First(item => item.Id == card.DistrictId);
            (employeeId, message) = _operations.HirePostman(card.Passport, card.Surname, card.Name,
                card.Patronymic, card.Login, card.Password, district);
            if (message != null) {
                districts = _queries.Districts();
                if (!districts.Contains(district)) {
                    card.DistrictId = null;
                } // if

                Utils.Fail(message);
            } // if
        } while (message != null);

        LoadUserData();
        TbcSelectedIndex = 3;
        DistrictsTabIndex = 1;

        var postman = Postmen.FirstOrDefault(item => item.Id == employeeId);
        Status = postman == null
            ? "Список работников изменился. Проверьте участки"
            : $"Принят почтальон {postman.EmployeeLabel}, ему передан участок № {district.Number}";
    } // HirePostmanExec

    #endregion


    #region Уволить почтальона

    private void FirePostmanExec(object obj) {
        var inputWindow = new InputWindow("Увольнение почтальона",
            new InputField("Почтальон", _queries.WorkingPostmen(), nameof(PostmanLoad.EmployeeLabel)) {
                SelectFirst = false
            }) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        var postman = (PostmanLoad)inputWindow.Values[0];
        if (!Utils.Confirm($"Уволить почтальона {postman.EmployeeLabel}? Его участки ({postman.DistrictCount:n0}) " +
                           "перейдут к наименее загруженным почтальонам.", MessageBoxResult.No)) {
            return;
        } // if

        var message = _operations.FirePostman(postman);
        LoadUserData();
        if (message != null) {
            Utils.Fail(message);
            return;
        } // if

        TbcSelectedIndex = 3;
        DistrictsTabIndex = 1;
        Status = $"Почтальон {postman.EmployeeLabel} уволен. Передано участков: {postman.DistrictCount:n0}";
    } // FirePostmanExec

    #endregion


    #region Передать участок

    // заведующий раздаёт участки вручную: например, перед увольнением
    // или второй участок новому почтальону
    private void ReassignDistrictExec(object obj) {
        TbcSelectedIndex = 3;
        DistrictsTabIndex = 1;

        var inputWindow = new InputWindow("Передача участка другому почтальону",
            new InputField("Участок и его почтальон", _queries.Districts(), nameof(District.DistrictLabel)) {
                SelectFirst = false
            },
            new InputField("Новый почтальон", _queries.WorkingPostmen(), nameof(PostmanLoad.EmployeeLabel)) {
                SelectFirst = false
            }) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        var district = (District)inputWindow.Values[0];
        var postman = (PostmanLoad)inputWindow.Values[1];

        var message = _operations.ReassignDistrict(district, postman.Id);
        LoadUserData();
        if (message != null) {
            Utils.Fail(message);
            return;
        } // if

        Status = $"Участок № {district.Number} передан почтальону {postman.EmployeeLabel}";
    } // ReassignDistrictExec

    #endregion


    #region Новый клиент

    // клиента у окошка регистрирует оператор; логин и пароль обязательны
    private void NewSubscriberExec(object obj) {
        if (!IsOperator || !CheckRoles()) {
            return;
        } // if

        var card = new ClientCard();
        var streets = _catalog.Streets();

        int? subscriberId;
        string? message;
        do {
            var clientWindow = new ClientWindow("Новый клиент", card, streets) {
                Owner = Application.Current.MainWindow
            };
            if (clientWindow.ShowDialog() != true || !CheckRoles()) {
                return;
            } // if

            (subscriberId, message) = _operations.RegisterSubscriber(card.Passport, card.Surname, card.Name,
                card.Patronymic, card.HouseId!.Value, card.Flat, card.Login, card.Password);
            if (message != null) {
                Utils.Fail(message);
            } // if
        } while (message != null);

        ClearResults();
        SelectedSubscriber = null;
        Subscribers = _queries.Subscribers();
        TbcSelectedIndex = 2;

        var client = Subscribers.FirstOrDefault(item => item.Id == subscriberId);
        if (client == null) {
            Status = "Список клиентов изменился. Проверьте регистрацию";
            return;
        } // if

        // После регистрации оставляем нового клиента выбранным в таблице.
        SelectedSubscriber = client;
        Status = $"Зарегистрирован клиент {client.ShortName}, {client.Address}";

        if (Utils.Confirm($"Клиент {client.ShortName} зарегистрирован. Оформить ему подписку?")) {
            Subscribe(client);
        } // if
    } // NewSubscriberExec

    #endregion


    #region Изменить адрес клиента

    // подписки идут за клиентом, участок доставки меняется вместе с домом
    private void ChangeAddressExec(object obj) {
        if (!ChangeAddressCommand.CanExecute(obj) || !CheckRoles()) {
            return;
        } // if

        var client = SelectedSubscriber!;
        var original = _catalog.FindSubscriber(client.Id);
        if (original == null || original.PersonId != client.PersonId) {
            RefreshClient(client);
            Utils.Fail("Подписчик не найден. Выберите клиента заново");
            return;
        } // if

        var houses = _queries.Houses();
        var inputWindow = new InputWindow($"Адрес клиента {client.ShortName} (№ {client.Id})",
            new InputField("Дом", houses, nameof(HouseAddress.Address)) {
                InitialValue = houses.FirstOrDefault(item => item.Id == original.HouseId), SelectFirst = false
            },
            new InputField("Квартира (для частного дома оставьте поле пустым)") {
                InitialValue = original.Flat?.ToString(), Optional = true
            }) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true) {
            return;
        } // if

        if (!CheckRoles()) {
            return;
        } // if

        var house = (HouseAddress)inputWindow.Values[0];
        int? flat;

        try {
            flat = ClientCard.ParseFlat((string)inputWindow.Values[1]);
        } // try

        catch (InvalidDataException ex) {
            Utils.Fail(ex.Message);
            return;
        } // try-catch

        if (house.Id == original.HouseId && flat == original.Flat) {
            var current = RefreshClient(client);
            if (current != null) {
                Status = current.Address == client.Address
                    ? "Адрес остался прежним"
                    : $"Адрес клиента {current.ShortName} обновлён: {current.Address}";
            } // if
            return;
        } // if

        var message = _catalog.ChangeAddress(original, house.Id, flat);
        var moved = RefreshClient(client);
        if (message != null) {
            Utils.Fail(message);
            return;
        } // if

        if (moved != null) {
            Status = $"Адрес клиента {client.ShortName} изменён: {moved.Address}, участок № {moved.DistrictNumber}";
        } // if
    } // ChangeAddressExec


    // В другом окне могли изменить адрес или вернуть исходные данные.
    private SubscriberAddress? RefreshClient(SubscriberAddress client) {
        var subscribers = _queries.Subscribers();
        var current = subscribers.FirstOrDefault(item => item.Id == client.Id && item.PersonId == client.PersonId &&
                                                        item.Passport == client.Passport);
        if (current != client) {
            ClearResults();
            Subscribers = subscribers;
            SelectedSubscriber = current;
        } // if

        if (current == null) {
            Status = "Клиент больше не найден. Выберите клиента заново";
        } // if

        return current;
    } // RefreshClient

    #endregion


    #region Оформить подписку

    // подписка клиенту, выбранному в таблице клиентов; если не выбран - выбирается в окне
    private void SubscribeExec(object obj) => Subscribe(SelectedSubscriber);


    // заказ клиента: каждое издание - отдельная подписка со своей квитанцией,
    // отказ по одному изданию не отменяет остальные
    private void Subscribe(SubscriberAddress? client) {
        if (!IsOperator || !CheckRoles()) {
            return;
        } // if

        var subscribers = _queries.Subscribers();
        var order = new SubscriptionWindowViewModel(Today, subscribers, _catalog.Publications()) {
            Subscriber = subscribers.FirstOrDefault(item => item.Id == client?.Id && item.Passport == client.Passport)
        };
        var subscriptionWindow = new SubscriptionWindow(order) {
            Owner = Application.Current.MainWindow
        };
        if (subscriptionWindow.ShowDialog() != true || !CheckRoles()) {
            return;
        } // if

        var subscriber = order.Subscriber!;

        var (created, results, receipts, total) = PlaceOrder(subscriber, order.Lines);
        LoadUserData();
        SelectedSubscriber = Subscribers.FirstOrDefault(item => item.Id == subscriber.Id &&
                                                              item.Passport == subscriber.Passport);
        TbcSelectedIndex = 2;
        Status = $"{subscriber.ShortName}: оформлено подписок {created:n0} из {order.Lines.Count:n0}. " +
                 $"К оплате {total:n2} руб.";

        var text = Status + "\n\n" + string.Join("\n", results);
        if (created == 0) {
            Utils.Fail(text);
            return;
        } // if

        if (receipts.Count < created) {
            text += "\n\nДля повторной выдачи выберите клиента на вкладке «Клиенты» и нажмите «Квитанция клиенту».";
        } // if

        if (receipts.Count == 0) {
            Utils.Info(text);
            return;
        } // if

        if (Utils.Confirm($"{text}\n\nКвитанции сохранены в папку\n{Path.GetDirectoryName(receipts[0])}\n\n" +
                          "Открыть их?")) {
            foreach (var receipt in receipts) {
                Utils.OpenFile(receipt);
            } // foreach receipt
        } // if
    } // Subscribe


    // Ошибка выдачи квитанции не отменяет подписку и не прерывает обработку остальных изданий.
    private (int Created, List<string> Results, List<string> Receipts, double Total) PlaceOrder(
        SubscriberAddress subscriber, List<OrderLine> lines) {
        // итог по каждому изданию, файлы квитанций, число оформленных подписок
        List<string> results = [];
        List<string> receipts = [];
        var created = 0;
        var total = 0d;

        foreach (var line in lines) {
            var title = $"{line.Publication.IndexAndTitle} с {line.DateStart:MM.yyyy}, " +
                        $"{line.Duration} мес., {line.Copies:n0} экз.";

            // отказ процедуры приходит фразой, отказ триггера - исключением базы
            int? subscriptionId;
            string? message;

            try {
                (subscriptionId, message) = _operations.CreateSubscription(subscriber, OperatorId,
                    line.Publication.Id, line.DateStart, line.Duration, line.Copies, line.Cost);
            } // try

            catch (Exception ex) {
                subscriptionId = null;
                message = DbErrors.Text(ex);
            } // try-catch

            if (message != null) {
                results.Add($"{title} - отказано: {message}");
                continue;
            } // if

            created++;
            total += line.Cost;
            var result = $"{title} - оформлено, {line.Cost:n2} руб., квитанция № {subscriptionId}";

            // подписка уже оформлена: если файл не записался, квитанцию можно выдать повторно

            try {
                var receipt = _queries.Receipt(subscriptionId!.Value, subscriber.Id);
                receipts.Add(SaveReceipt(receipt));
            } // try

            catch (Exception ex) {
                result += $". PDF не сохранён. {DbErrors.Text(ex)}";
            } // try-catch

            results.Add(result);
        } // foreach line

        return (created, results, receipts, total);
    } // PlaceOrder


    // файл квитанции строится по данным, сохранённым в базе: повторная выдача
    // даёт тот же состав, срок и сумму
    private static string SaveReceipt(Receipt receipt) =>
        PdfFiles.Save(new ReceiptDocument(receipt), "Receipts", $"Receipt_{receipt.Id}");

    #endregion


    #region Квитанция по подписке

    // подписчик получает файл квитанции по любой своей подписке
    private void ReceiptExec(object obj) {
        if (ReceiptCommand.CanExecute(obj) && CheckRoles()) {
            IssueReceipt(SelectedSubscription!);
        } // if
    } // ReceiptExec


    private void ClientReceiptExec(object obj) {
        if (!ClientReceiptCommand.CanExecute(obj) || !CheckRoles()) {
            return;
        } // if

        var client = RefreshClient(SelectedSubscriber!);
        if (client == null) {
            return;
        } // if

        var subscriptions = _queries.SubscriberHistory(client.Id, Today);
        if (subscriptions.Count == 0) {
            Utils.Info($"У клиента {client.ShortName} нет оформленных подписок");
            return;
        } // if

        var historyWindow = new SubscriberHistoryWindow(client, subscriptions) {
            Owner = Application.Current.MainWindow
        };
        if (historyWindow.ShowDialog() != true || !CheckRoles()) {
            return;
        } // if

        IssueReceipt(historyWindow.SelectedSubscription!, client);
    } // ClientReceiptExec


    // В своём кабинете подписчик получает квитанцию с текущим адресом.
    // Для оператора проверяем тот адрес, который он видел в окне выбора.
    private void IssueReceipt(SubscriptionState subscription, SubscriberAddress? client = null) {
        var receipt = _queries.Receipt(subscription.Id, client?.Id ?? SubscriberId);
        if (client != null && receipt.Address != client.Address) {
            RefreshClient(client);
            Status = "Адрес изменился. Проверьте адрес клиента и выберите квитанцию заново";
            return;
        } // if

        string path;

        try {
            path = SaveReceipt(receipt);
        } // try

        catch (IOException ex) {
            Utils.Fail($"Квитанция № {subscription.Id} не сохранена. {ex.Message}");
            return;
        } // try-catch

        Status = $"Квитанция № {subscription.Id} сохранена: {Path.GetFileName(path)}";
        if (Utils.Confirm($"Квитанция № {subscription.Id} ({subscription.Title}) сохранена в файл\n{path}\n\n" +
                          "Открыть её?")) {
            Utils.OpenFile(path);
        } // if
    } // IssueReceipt

    #endregion


    #region Новое издание

    private void NewPublicationExec(object obj) {
        InputField[] fields = [
            new InputField("Подписной индекс (до 12 знаков)"),
            new InputField("Название (до 100 знаков)"),
            new InputField("Вид издания", _catalog.PublicationTypes(), nameof(PublicationType.Name)),
            new InputField("Цена одного экземпляра за месяц, руб. (например, 120,50)")
        ];

        while (IsOperator && CheckRoles()) {
            var inputWindow = new InputWindow("Новое подписное издание", fields) {
                Owner = Application.Current.MainWindow
            };
            if (inputWindow.ShowDialog() != true || !CheckRoles()) {
                return;
            } // if

            // После ошибки оператор исправляет одно поле, остальные значения сохраняются.
            for (var i = 0; i < fields.Length; i++) {
                fields[i].InitialValue = inputWindow.Values[i];
            } // for i

            var pubIndex = (string)inputWindow.Values[0];
            var title = (string)inputWindow.Values[1];
            var type = (PublicationType)inputWindow.Values[2];
            if (pubIndex.Length > 12 || title.Length > 100) {
                Utils.Fail("Индекс - до 12 знаков, название - до 100 знаков");
                continue;
            } // if

            double price;

            try {
                price = ParsePrice((string)inputWindow.Values[3]);
            } // try

            catch (InvalidDataException ex) {
                Utils.Fail(ex.Message);
                continue;
            } // try-catch

            var message = _catalog.AddPublication(pubIndex, title, type.Id, price);
            if (message != null) {
                Utils.Fail(message);
                continue;
            } // if

            ClearResults();
            Publications = _catalog.Publications();
            SelectedPublication = Publications.FirstOrDefault(item => item.PubIndex == pubIndex);
            TbcSelectedIndex = 0;
            Status = $"В каталог добавлено издание {pubIndex} «{title}», {price:n2} руб. в месяц";
            return;
        } // while
    } // NewPublicationExec

    #endregion


    #region Изменить цену издания

    // выданные квитанции хранят цену на день оформления и не меняются
    private void ChangePriceExec(object obj) {
        if (!IsOperator || !CheckRoles()) {
            return;
        } // if

        var publications = _catalog.Publications();
        var inputWindow = new InputWindow("Новая цена издания",
            new InputField("Издание", publications, nameof(Publication.PriceLabel)) {
                InitialValue = publications.FirstOrDefault(item => item.Id == SelectedPublication?.Id),
                SelectFirst = false
            },
            new InputField("Новая цена одного экземпляра за месяц, руб. (например, 120,50)")) {
            Owner = Application.Current.MainWindow
        };
        if (inputWindow.ShowDialog() != true || !CheckRoles()) {
            return;
        } // if

        var publication = (Publication)inputWindow.Values[0];

        double price;

        try {
            price = ParsePrice((string)inputWindow.Values[1]);
        } // try

        catch (InvalidDataException ex) {
            Utils.Fail(ex.Message);
            return;
        } // try-catch

        var previous = Publications.FirstOrDefault(item => item.Id == publication.Id);
        var message = _catalog.ChangePrice(publication, price);
        Publications = _catalog.Publications();
        SelectedPublication = Publications.FirstOrDefault(item => item.Id == publication.Id);
        TbcSelectedIndex = 0;

        if (message != null || SelectedPublication == null) {
            Status = message ?? "Издания нет в каталоге";
            return;
        } // if

        if (previous != null && price.Equals(publication.Price) && price.Equals(previous.Price)) {
            Status = "Цена осталась прежней";
            return;
        } // if

        Status = $"Цена издания {publication.IndexAndTitle}: {SelectedPublication.Price:n2} руб. в месяц. " +
                 "Выданные квитанции сохраняют прежнюю цену";
    } // ChangePriceExec


    // цена из поля ввода - одно правило для нового издания и новой цены: число больше нуля
    // не больше чем с двумя знаками после запятой, иначе квитанция не сойдётся в копейках
    private static double ParsePrice(string text) {
        var value = text.Trim().Replace(',', '.');
        var point = value.IndexOf('.');
        if ((point >= 0 && value.Length - point > 3) ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount <= 0) {
            throw new InvalidDataException("Введите цену больше нуля, до двух знаков после запятой, например 120,50");
        } // if

        // В базе цена хранится как float. При переводе в double должны сохраниться копейки.
        var price = (double)amount;
        if (price.ToString("f2") != amount.ToString("f2")) {
            throw new InvalidDataException("Слишком большая цена, теряется точность до копеек");
        } // if

        return price;
    } // ParsePrice

    #endregion

} // class MainWindowViewModel
