namespace ListAgent;

public static class Errors
{
    public static string Describe(Exception ex) => ex switch
    {
        OperationCanceledException => "Запрос остановлен или истекло время ожидания.",
        System.Net.Http.HttpRequestException => "Не удалось установить защищённое соединение с GigaChat. Проверь интернет или настройки прокси.",
        System.Security.Cryptography.CryptographicException => "Windows не смогла прочитать ключ. Сохрани новый в разделе «Подключение».",
        FormatException => "Вставь полный Authorization key из кабинета GigaChat.",
        _ => ex.Message
    };
}
