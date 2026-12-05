namespace ListAgent;

public sealed record AgentOptions(string Mode="approval",bool Commands=true,bool Images=true,bool Web=false)
{
    public static readonly HashSet<string> ReadTools = ["get_project_info","get_system_folders","find_folder","list_files","read_file","search_files","find_project_files","read_url","git_status","git_diff","find_applications"];
    public bool Permits(string tool) => (Mode!="readonly" || ReadTools.Contains(tool))
        && (Commands || tool is not ("run_command" or "open_terminal" or "open_application")) && (Images || tool!="generate_image") && (Web || tool!="read_url");
    public void Validate(){if(Mode is not ("approval" or "readonly" or "autoedit"))throw new System.IO.IOException("Неизвестный режим разрешений.");}
}
