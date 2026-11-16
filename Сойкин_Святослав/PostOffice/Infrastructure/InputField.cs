using System.Collections;

namespace PostOffice.Infrastructure;

// Описание одного поля окна ввода.
// Для списка задаётся свойство, которое нужно показывать. Остальные поля - текстовые.
public class InputField(string prompt, IEnumerable values, string displayPath)
{

    // подпись поля
    public string Prompt { get; set; } = prompt;


    // допустимые значения списка
    public IEnumerable Values { get; set; } = values;


    // свойство элемента, показываемое в списке
    public string DisplayPath { get; set; } = displayPath;


    // при редактировании - текущая строка списка или текст поля
    public object? InitialValue { get; set; }


    // для ответственных операций пользователь выбирает строку сам
    public bool SelectFirst { get; set; } = true;


    // поле свободного ввода можно оставить пустым: тогда возвращается пустая строка
    public bool Optional { get; set; }


    // поле свободного ввода
    public InputField(string prompt) : this(prompt, new List<string>(), "") { } // InputField

} // class InputField
