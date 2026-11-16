using System.IO;

namespace PostOffice.Models;

// Анкета принимаемого почтальона: человек, учётная запись и выделяемый участок
public class PostmanCard : PersonCard
{
    // участок, который переходит к новому почтальону, null - участок не выбран
    public int? DistrictId { get; set; }


    // Проверка анкеты, участка и данных для входа.
    public void Check(bool loginRequired) {
        CheckPerson();
        if (DistrictId == null) {
            throw new InvalidDataException("Выберите участок");
        } // if

        CheckAccount(loginRequired);
    } // Check

} // class PostmanCard
