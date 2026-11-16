using DataLayer.Models.Dto;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PostOffice.Documents;

// Квитанция о подписке в PDF: номер и дата оформления, подписчик и адрес доставки,
// что выписано и на какой срок, общая стоимость подписки. Все значения берутся
// из базы: условия подписки сохранены, ФИО и адрес доставки - текущие
public class ReceiptDocument(Receipt receipt) : IDocument
{
    // фамилия, имя и отчество подписчика полностью
    private string FullName => receipt.Patronymic == null
        ? $"{receipt.Surname} {receipt.Name}"
        : $"{receipt.Surname} {receipt.Name} {receipt.Patronymic}";


    public void Compose(IDocumentContainer container) {
        container.Page(page => {
            page.Size(PageSizes.A5.Landscape());
            page.Margin(1.2f, Unit.Centimetre);
            // шрифт - встроенный в библиотеку Lato: документ выглядит одинаково на любом компьютере
            page.DefaultTextStyle(text => text.FontSize(10));

            page.Header().Element(ComposeHeader);
            page.Content().Element(ComposeContent);
            page.Footer().Element(ComposeFooter);
        });
    } // Compose


    // номер квитанции и дата оформления
    private void ComposeHeader(IContainer container) {
        container.Column(column => {
            column.Item().Text("Почтовое отделение").FontSize(9).FontColor(Colors.Grey.Darken1);
            column.Item().Text($"Квитанция № {receipt.Id} о подписке на периодическое издание").FontSize(14).Bold();
            column.Item().Text($"Дата оформления: {receipt.IssueDate:dd.MM.yyyy}");
        });
    } // ComposeHeader


    // подписчик, что выписано, на какой срок и общая стоимость
    private void ComposeContent(IContainer container) {
        container.PaddingVertical(10).Column(column => {
            column.Spacing(4);

            column.Item().Text(text => {
                text.Span("Подписчик: ").Bold();
                text.Span(FullName);
            });
            column.Item().Text(text => {
                text.Span("Адрес доставки: ").Bold();
                text.Span(receipt.Address);
            });

            // В квитанции одно издание. Название и индекс занимают всю ширину листа.
            column.Item().PaddingTop(6).Text(text => {
                text.Span($"Индекс {receipt.PubIndex}   ").Bold();
                text.Span($"{receipt.PublicationType} «{receipt.Title}»");
            });

            column.Item().PaddingTop(6).Table(table => {
                table.ColumnsDefinition(columns => {
                    columns.ConstantColumn(150);    // срок подписки
                    columns.ConstantColumn(60);     // месяцев
                    columns.ConstantColumn(80);     // экземпляров
                    columns.RelativeColumn();       // цена за месяц
                    columns.RelativeColumn();       // стоимость
                });

                table.Header(header => {
                    header.Cell().Element(HeaderCell).Text("Срок подписки");
                    header.Cell().Element(HeaderCell).AlignRight().Text("Месяцев");
                    header.Cell().Element(HeaderCell).AlignRight().Text("Экземпляров");
                    header.Cell().Element(HeaderCell).AlignRight().Text("Цена за месяц, руб.");
                    header.Cell().Element(HeaderCell).AlignRight().Text("Стоимость, руб.");
                });

                table.Cell().Element(Cell).Text($"с {receipt.DateStart:dd.MM.yyyy} по {receipt.DateEnd:dd.MM.yyyy}");
                table.Cell().Element(Cell).AlignRight().Text($"{receipt.Duration}");
                table.Cell().Element(Cell).AlignRight().Text($"{receipt.Copies:n0}");
                table.Cell().Element(Cell).AlignRight().Text($"{receipt.Price:n2}");
                table.Cell().Element(Cell).AlignRight().Text($"{receipt.Cost:n2}");
            });

            column.Item().PaddingTop(8).AlignRight()
                .Text($"Итого к оплате: {receipt.Cost:n2} руб.").FontSize(13).Bold();
        });
    } // ComposeContent


    // кто оформил подписку, место для подписей
    private void ComposeFooter(IContainer container) {
        container.Row(row => {
            row.RelativeItem().Text($"Сотрудник: {receipt.OperatorShortName}  ____________");
            row.RelativeItem().AlignRight().Text("Подпись подписчика  ____________");
        });
    } // ComposeFooter


    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Lighten3).Padding(3).DefaultTextStyle(text => text.Bold());


    private static IContainer Cell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(3);

} // class ReceiptDocument
