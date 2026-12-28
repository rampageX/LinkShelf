using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using LinkShelf.Core;
static class Tests
{
    static int count;
    static void Check(bool ok,string name) { if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);count++; }
    static void Throws(Action action,string name){try{action();}catch{Check(true,name);return;}throw new Exception("Expected failure: "+name);}
    static int Main()
    {
        try
        {
            Check(L.ForCulture("zh-CN","取消")=="取消" && L.ForCulture("zh-TW","取消")=="取消",
                "Chinese UI language and regional Chinese fallback");
            Check(L.ForCulture("en-US","取消")=="Cancel" && L.ForCulture("de-DE","取消")=="Cancel",
                "English UI language and non-Chinese fallback");
            Check(L.ForCulture("en-US","迁移成功：{0:N0} 个文件，{1}。\n原路径：{2}\n目标：{3}\n类型：{4}",
                  2,"1 MiB",@"C:\source",@"D:\target","Junction /J").Contains("Migration succeeded: 2 files"),
                "English migration result formatting");
            Check(L.ForCulture("en-US","目标不存在")=="Target missing" &&
                  Paths.IsMissingTarget(new LinkRow{Path=@"C:\missing",Target=@"D:\missing",
                    Size=new SizeResult(0,0,1,0,false,"目标不存在")}),
                "localized display preserves invariant cached status");
            var junction=Reparse.Parse(@"C:\缓存",Reparse.Build(Reparse.Mount,@"D:\数据\目录"));
            Check(junction.Target==@"D:\数据\目录" && junction.Tag==Reparse.Mount,"junction Unicode roundtrip");
            var symbolic=Reparse.Parse(@"C:\link",Reparse.Build(Reparse.Symlink,@"D:\target"));
            Check(symbolic.Target==@"D:\target" && !symbolic.Relative,"absolute symlink roundtrip");
            var network=Reparse.Parse(@"C:\link",Reparse.Build(Reparse.Symlink,@"\\nas\share\目录"));
            Check(network.Target==@"\\nas\share\目录","UNC symlink roundtrip");
            Throws(()=>Reparse.Parse("x",new byte[7]),"reject truncated header");
            var malformed=Reparse.Build(Reparse.Mount,@"D:\x");malformed[10]=255;
            Throws(()=>Reparse.Parse("x",malformed),"reject out-of-bounds target");
            Check(Paths.Contains(@"D:\data",@"D:\data\child"),"nested target detection");
            Check(!Paths.Contains(@"D:\data",@"D:\database"),"path-component boundary");
            var r1=new LinkRow{Path=@"C:\a",Target=@"D:\data"};
            var r2=new LinkRow{Path=@"C:\b",Target=@"d:\DATA"};
            var r3=new LinkRow{Path=@"C:\c",Target=@"D:\data\sub"};
            Check(Paths.UniqueRoots(new[]{r1,r2,r3}).Count==1,"same and nested target deduplication");
            Check(r1.Offloaded && !new LinkRow{Path=@"E:\a",Target=@"D:\data"}.Offloaded,"C-only transfer accounting");
            Check(!new LinkRow{Path=@"C:\a",Target=@"\\nas\x"}.Offloaded,"network excluded from transfer total");
            var alias=new LinkRow{Path=@"C:\alias",Target=@"E:\alias",Size=new SizeResult(1,1,0,0,true,"正常","",@"D:\data")};
            Check(Paths.UniqueRoots(new[]{r1,alias}).Count==1,"resolved alias deduplication");
            Check(!new LinkRow{Path=@"C:\a",Target=@"D:\alias",Size=new SizeResult(1,1,0,0,true,"正常","",@"C:\real")}.Offloaded,"alias back to C excluded");
            var missing=new LinkRow{Path=@"C:\missing",Target=@"D:\data",Size=new SizeResult(0,0,1,0,false,"目标不存在")};
            var validChild=new LinkRow{Path=@"C:\child",Target=@"D:\data\child",Size=new SizeResult(4096,1,0,0,true,"正常")};
            var countable=Paths.CountableOffloads(new[]{missing,validChild});
            Check(Paths.IsMissingTarget(missing) && !Paths.IsMissingTarget(validChild) &&
                  countable.SequenceEqual(new[]{validChild}),"missing target excluded from offload accounting");
            Check(Paths.UniqueRoots(countable).Single()==validChild,"missing parent cannot suppress valid child total");
            var inaccessible=new LinkRow{Path=@"C:\partial",Target=@"E:\partial",Size=new SizeResult(1024,2,1,0,false,"部分大小 · 有读取失败")};
            Check(Paths.CountableOffloads(new[]{missing,inaccessible}).Single()==inaccessible,
                  "permission and partial scan errors remain in offload accounting");
            AttributeIndexTests();
            byte[] name=Encoding.Unicode.GetBytes("缓存\0"),parent=Encoding.Unicode.GetBytes("C:\\\0");
            byte[] packet=new byte[40+name.Length+parent.Length];
            void W(int off,uint v)=>BitConverter.GetBytes(v).CopyTo(packet,off);
            W(0,1);W(8,1);W(12,1);W(20,1);W(28,1);W(32,40);W(36,(uint)(40+name.Length));name.CopyTo(packet,40);parent.CopyTo(packet,40+name.Length);
            Check(EverythingIpc.Parse(packet).Single().EndsWith("缓存"),"IPC Unicode result decoding");
            W(32,uint.MaxValue);Throws(()=>EverythingIpc.Parse(packet),"IPC rejects invalid offsets");
            W(32,40);W(8,2);Throws(()=>EverythingIpc.Parse(packet),"IPC rejects truncated result set");
            Check(NaturalTextComparer.Instance.Compare("Folder2","Folder10")<0,"natural number ordering");
            Check(NaturalTextComparer.Instance.Compare("a999999999999999999999","a1000000000000000000000")<0,"large numeric names without overflow");
            Check(NaturalTextComparer.Instance.Compare("Cache2","cache2")==0,"case insensitive natural ordering");
            GroupingTest();
            PersistenceTest();
            if(OperatingSystem.IsWindows()) NativeTest();
            Console.WriteLine($"{count} checks passed; Windows native checks "+(OperatingSystem.IsWindows()?"executed":"pending on Windows"));
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static void AttributeIndexTests()
    {
        int calls=0;
        Check(EverythingIpc.ProbeAttributes((command,arg)=>
        {
            calls++;
            if(command!=411 || arg!=6) throw new Exception("Unexpected fast-path IPC command");
            return 1;
        })==true && calls==1,"indexed attributes detected with a single IPC call");

        bool? Probe(long? attributes=0,long? major=1,long? minor=5,long? revision=0,long? loaded=1) =>
            EverythingIpc.ProbeAttributes((command,arg)=>command switch
            {
                411 when arg==6 => attributes,
                0 when arg==0 => major,
                1 when arg==0 => minor,
                2 when arg==0 => revision,
                401 when arg==0 => loaded,
                _ => throw new Exception("Unexpected attribute IPC command")
            });
        Check(Probe()==false,"Everything 1.5 with loaded database and disabled attribute index");
        Check(Probe(minor:4,revision:1)==false,"Everything 1.4.1 supports attribute indexing probe");
        Check(Probe(minor:4,revision:0)==null && Probe(minor:3)==null,"legacy clients are not falsely warned");
        Check(Probe(attributes:null)==null && Probe(major:null)==null && Probe(minor:null)==null &&
            Probe(minor:4,revision:null)==null && Probe(loaded:null)==null,"IPC failure is unknown, not disabled");
        Check(Probe(loaded:0)==null && Probe(major:0)==null,"unready database or unknown client is not falsely warned");
        Check(L.ForCulture("en-US","继续查询")=="Continue query" &&
            L.ForCulture("en-US","Everything 属性索引未开启")=="Everything attribute indexing is disabled",
            "attribute index warning is bilingual");
    }
    static void GroupingTest()
    {
        var old1=new LinkRow{Path=@"C:\old1"};
        var old2=new LinkRow{Path=@"C:\old2"};
        var fresh2=new LinkRow{Path=@"C:\new2"};
        var fresh1=new LinkRow{Path=@"C:\new1"};
        var existingOrder=new[]{old2,fresh2,old1,fresh1};
        var newSet=new HashSet<string>(StringComparer.OrdinalIgnoreCase){@"c:\NEW2",@"C:\new1"};
        Check(LinkOrdering.NewFirst(existingOrder,newSet).SequenceEqual(new[]{fresh2,fresh1,old2,old1}),
            "new links pinned first with both groups retaining column order");
        Check(LinkOrdering.NewFirst(existingOrder,new HashSet<string>()).SequenceEqual(existingOrder),
            "no new links preserves original sorting");
        Check(LinkOrdering.NewFirst(new[]{fresh2,fresh1},newSet).SequenceEqual(new[]{fresh2,fresh1}),
            "all-new list preserves sorting without a divider");
    }
    static void PersistenceTest()
    {
        string directory=Path.Combine(Path.GetTempPath(),"LinkShelf_PersistTest_"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store=new PersistentStore(directory);
            Check(store.CreatedUtc==null && store.PreviousLinks("instance A")==null,"first launch has no size cache or link baseline");
            var measured=new SizeResult(1048576,12,0,2,true,"正常 · 跳过内部链接","",@"D:\real");
            Check(store.SetSize(@"D:\cache",measured),"local size cache accepted");
            Check(!store.SetSize(@"\\nas\share",measured),"network size remains session-only");
            store.SaveSizes();
            var created=store.CreatedUtc;
            store.SaveLinks("instance A",new[]{@"C:\A",@"c:\a",@"C:\B"});
            store.SaveLinks("instance B",new[]{@"D:\other"});
            var reloaded=new PersistentStore(directory);
            Check(reloaded.Sizes.TryGetValue(@"d:\CACHE",out var saved) && saved==measured &&
                  !reloaded.Sizes.ContainsKey(@"\\nas\share") && reloaded.CreatedUtc==created,
                  "restart restores persistent size and creation timestamp");
            Check(reloaded.PreviousLinks("INSTANCE a") is { Count:2 } links && links.Contains(@"C:\a") &&
                  reloaded.PreviousLinks("instance B") is { Count:1 },"instance snapshots isolated and deduplicated");
            Check(PersistentStore.NewlyDiscovered(new[]{@"C:\A",@"C:\new",@"c:\NEW"},reloaded.PreviousLinks("instance A"))
                  .SetEquals(new[]{@"C:\new"}),"new links highlighted by path only");
            Check(PersistentStore.NewlyDiscovered(new[]{@"C:\existing"},null).Count==0,
                  "first launch never marks all links new");
            reloaded.SaveLinks("instance A",Array.Empty<string>());
            Check(new PersistentStore(directory).PreviousLinks("instance A") is { Count:2 },
                  "unexpected empty scan preserves nonempty baseline");
            var fresh=new PersistentStore(directory);
            fresh.SaveLinks("instance C",Array.Empty<string>());
            Check(new PersistentStore(directory).PreviousLinks("instance C") is { Count:0 },
                  "first empty scan creates real baseline");
            File.WriteAllText(Path.Combine(directory,"LinkShelf.links.json"),"{broken");
            var broken=new PersistentStore(directory);
            Check(broken.SnapshotLoadFailed && broken.PreviousLinks("instance A")==null &&
                  broken.Sizes.ContainsKey(@"D:\cache"),"bad snapshot cannot erase size cache");
            File.WriteAllText(Path.Combine(directory,"LinkShelf.sizes.json"),"{broken");
            var brokenSize=new PersistentStore(directory);
            Check(brokenSize.SizeLoadFailed && brokenSize.Sizes.Count==0,"bad size cache ignored safely");
        }
        finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }
    }
    static void NativeTest()
    {
        string root=Path.Combine(Path.GetTempPath(),"LinkShelf_Test_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string a=Path.Combine(root,"targetA"),b=Path.Combine(root,"targetB"),link=Path.Combine(root,"link");
            Directory.CreateDirectory(a);Directory.CreateDirectory(b);File.WriteAllText(Path.Combine(a,"keep.txt"),"keep");
            Reparse.Create(link,a,Reparse.Mount);var row=Reparse.Read(link);
            Check(row.Target==a,"native create/read junction");
            var request=RetargetRequest.Parse(RetargetRequest.FromRow(row,b).Arguments());
            Check(request.Path==link && request.Target==b,"retarget request preserves paths and snapshot");
            Throws(()=>RetargetRequest.Parse([RetargetRequest.Switch,link,b]),"reject truncated elevated request");
            Throws(()=>RetargetRequest.Parse([RetargetRequest.Switch,link,b,"!"]), "reject malformed elevated request");
            var protectedRow=Reparse.Read(link); protectedRow.IsSystem=true;
            Throws(()=>RetargetRequest.FromRow(protectedRow,b),"reject system link before elevated request");
            var ordinary=RetargetRequest.Parse([RetargetRequest.Switch,a,b,Convert.ToBase64String(row.Raw)]);
            Throws(()=>ordinary.Execute(),"elevated request refuses ordinary directories");
            request.Execute();
            Check(Reparse.Read(link).Target==b && File.ReadAllText(Path.Combine(a,"keep.txt"))=="keep","verified retarget changes link only");
            Throws(()=>request.Execute(),"elevated request refuses stale snapshot");
            Throws(()=>Reparse.Delete(row),"stale link snapshot rejected");
            row=Reparse.Read(link);Check(row.Target==b,"native retarget junction");
            Reparse.Delete(row);Check(!Directory.Exists(link)&&Directory.Exists(b)&&File.ReadAllText(Path.Combine(a,"keep.txt"))=="keep","native delete preserves targets");
            Throws(()=>Reparse.Create(a,b,Reparse.Mount),"existing ordinary directory never reused");
            var size=SizeScanner.Scan(a,default);Check(size.Complete&&size.Bytes==4&&size.Files==1,"native target size");
            Reparse.Create(link,a,Reparse.Mount);Directory.Delete(a,true);
            Check(Reparse.Read(link).Target==a,"broken junction target remains readable");
            var missingSize=SizeScanner.Scan(a,default);
            Check(missingSize.Status=="目标不存在" && !missingSize.Complete,"native missing target reported separately");
            Reparse.Delete(Reparse.Read(link));Check(!Directory.Exists(link),"broken junction deletion");
        }
        finally { if(Directory.Exists(root))Directory.Delete(root,true); }
    }
}
