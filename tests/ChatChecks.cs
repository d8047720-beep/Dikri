using System.IO;
using ListAgent;

static class ChatChecks
{
    public static void Run()
    {
        void Check(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("OK "+label);}
        var root=Path.GetFullPath("work/chat-checks-"+Guid.NewGuid().ToString("N"));
        var store=new Store(Path.Combine(root,"profile"));
        var project=Path.Combine(root,"project");Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project,"keep.txt"),"KEEP_PROJECT");
        store.SavePreferences(new());store.SetKey(Convert.ToBase64String("fixture:fixture"u8));
        var settings=Directory.GetFiles(store.Folder).ToDictionary(path=>Path.GetFileName(path)!,path=>FileService.Hash(File.ReadAllBytes(path)));
        var first=new Conversation{Name="First",Project=project,Turns=[new("question","answer",[]){Attachments=[new(Guid.NewGuid(),"note.txt","ATTACHMENT")]}]};
        var second=new Conversation{Name="Second",Pinned=true};var archived=new Conversation{Name="Archive",Archived=true};
        store.Save(first);store.Save(second);store.Save(archived);
        var keepPath=Path.Combine(store.Folder,"chats",second.Id+".json");var keepHash=FileService.Hash(File.ReadAllBytes(keepPath));
        store.DeleteChat(first.Id);
        Check(!File.Exists(Path.Combine(store.Folder,"chats",first.Id+".json")),"selected conversation JSON and its embedded attachments are removed");
        Check(new Store(store.Folder).LoadChats().Select(chat=>chat.Id).ToHashSet().SetEquals(new[]{second.Id,archived.Id}),"deleted chat stays deleted after loading a fresh store");
        Check(FileService.Hash(File.ReadAllBytes(keepPath))==keepHash&&File.ReadAllText(Path.Combine(project,"keep.txt"))=="KEEP_PROJECT","other chats and real project files are unchanged");
        Check(settings.All(pair=>FileService.Hash(File.ReadAllBytes(Path.Combine(store.Folder,pair.Key!)))==pair.Value),"keys and account settings remain unchanged");
        store.DeleteChat(first.Id);Check(store.LoadChats().Count==2,"deletion is idempotent when the selected file is already absent");
        using(var locked=new FileStream(keepPath,FileMode.Open,FileAccess.Read,FileShare.None)){
            bool failed=false;try{store.DeleteChat(second.Id);}catch(IOException){failed=true;}
            Check(failed&&File.Exists(keepPath),"locked history files fail without pretending the chat was deleted");
        }
        store.DeleteChat(second.Id);store.DeleteChat(archived.Id);
        Check(store.LoadChats().Count==0,"pinned and archived chats can be deleted, including the last stored chat");
    }
}
