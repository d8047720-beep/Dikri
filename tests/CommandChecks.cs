using ListAgent;

static class CommandChecks
{
    public static async Task Run()
    {
        var result = await Commands.Shell(Environment.CurrentDirectory,
            "Write-Output ('x' * 30000); Write-Output 'TEST_SUMMARY_END'; exit 7", _ => { }, default);
        if (result.code != 7 || !result.truncated || result.output.Length > 16000 ||
            !result.output.StartsWith("xxx") || !result.output.TrimEnd().EndsWith("TEST_SUMMARY_END"))
            throw new Exception("Long command output or exit code lost");
        Console.WriteLine("OK real PowerShell preserves exit code, output limit and final summary");

        var error = await Commands.Shell(Environment.CurrentDirectory,
            "Write-Error 'Ошибка проверки'; exit 9", _ => { }, default);
        if (error.code != 9 || !error.output.Contains("Ошибка проверки") ||
            error.output.Contains("#< CLIXML") || error.output.Contains("<Objs"))
            throw new Exception("PowerShell error output is not readable text");
        Console.WriteLine("OK real PowerShell returns readable Unicode errors without CLIXML");

        var quoted = await Commands.Shell(Environment.CurrentDirectory,
            "$value = 'строка \"с кавычками\"';\nWrite-Output $value; Write-Output 'вторая строка'", _ => { }, default);
        if (quoted.code != 0 || !quoted.output.Contains("строка \"с кавычками\"") ||
            !quoted.output.Contains("вторая строка"))
            throw new Exception("PowerShell command quoting or Unicode changed");
        Console.WriteLine("OK multiline commands preserve quotes, variables and Unicode");
    }
}
