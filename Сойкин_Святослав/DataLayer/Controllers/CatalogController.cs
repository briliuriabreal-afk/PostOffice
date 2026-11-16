using System.Data;
using DataLayer.Models;
using Microsoft.EntityFrameworkCore;

namespace DataLayer.Controllers;

// Каталог изданий, справочник улиц с домами, адрес подписчика - через EF Core.
// Изменения возвращают фразу отказа или null, если изменение выполнено;
// формат полей (не пусто, цена больше нуля) проверяет форма ввода
public class CatalogController
{

    // каталог изданий с видами, по названию
    public List<Publication> Publications() {
        using var db = new PostOfficeContext();
        return [.. db.Publications
            .Include(publication => publication.PublicationType)
            .OrderBy(publication => publication.Title)
        ];
    } // Publications


    // виды изданий
    public List<PublicationType> PublicationTypes() {
        using var db = new PostOfficeContext();
        return [.. db.PublicationTypes.OrderBy(type => type.Name)];
    } // PublicationTypes


    // новое подписное издание; индекс издания не повторяется
    public string? AddPublication(string pubIndex, string title, int publicationTypeId, double price) {
        using var db = new PostOfficeContext();

        pubIndex = pubIndex.Trim();
        title = title.Trim();
        if (db.Publications.Any(publication => publication.PubIndex == pubIndex)) {
            return $"Издание с индексом {pubIndex} уже есть в каталоге";
        } // if

        db.Publications.Add(new Publication {
            PubIndex = pubIndex,
            Title = title,
            PublicationTypeId = publicationTypeId,
            Price = price
        });
        db.SaveChanges();
        return null;
    } // AddPublication


    // новая цена издания; выданные квитанции хранят свою цену и не меняются
    public string? ChangePrice(Publication original, double price) {
        using var db = new PostOfficeContext();
        using var transaction = db.Database.BeginTransaction(IsolationLevel.RepeatableRead);

        var publication = db.Publications.Find(original.Id);
        if (publication == null || publication.PubIndex != original.PubIndex) {
            return "Издания нет в каталоге";
        } // if

        if (!publication.Price.Equals(original.Price)) {
            return "Пока окно было открыто, цена изменилась. Откройте окно заново";
        } // if

        if (!publication.Price.Equals(price)) {
            publication.Price = price;
            db.SaveChanges();
        } // if
        transaction.Commit();
        return null;
    } // ChangePrice


    // улицы отделения с их домами - выбор адреса: сначала улица, затем дом на ней
    public List<Street> Streets() {
        using var db = new PostOfficeContext();
        return [.. db.Streets
            .Include(street => street.Houses.OrderBy(house => house.Building))
            .OrderBy(street => street.Name)
        ];
    } // Streets


    // Дом и квартира для редактирования адреса
    public Subscriber? FindSubscriber(int subscriberId) {
        using var db = new PostOfficeContext();
        return db.Subscribers.Find(subscriberId);
    } // FindSubscriber


    // Подписки идут за клиентом. Проверяем, не изменил ли адрес другой оператор.
    public string? ChangeAddress(Subscriber original, int houseId, int? flat) {
        using var db = new PostOfficeContext();
        using var transaction = db.Database.BeginTransaction(IsolationLevel.RepeatableRead);

        var subscriber = db.Subscribers.Find(original.Id);
        if (subscriber == null || subscriber.PersonId != original.PersonId) {
            return "Подписчик не найден";
        } // if

        if (subscriber.HouseId != original.HouseId || subscriber.Flat != original.Flat) {
            return "Пока окно было открыто, адрес изменился. Откройте окно заново";
        } // if

        subscriber.HouseId = houseId;
        subscriber.Flat = flat;
        db.SaveChanges();
        transaction.Commit();
        return null;
    } // ChangeAddress

} // class CatalogController
