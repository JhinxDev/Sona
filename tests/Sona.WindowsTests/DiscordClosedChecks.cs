using System.Security.Cryptography;
using Sona.App.Windows;
using Sona.Core;

internal static class DiscordClosedChecks
{
    public static async Task<int> RunAsync()
    {
        var running=0;var count=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;Console.WriteLine("PASS "+label);}
        var root=Path.Combine(Path.GetTempPath(),"sona-discord-closed-"+Guid.NewGuid().ToString("N"));
        var file=Path.Combine(root,"fixture.dpapi");var vault=new ProtectedCredentials(file);
        vault.Save(new(){ClientId="123456789",ClientSecret="fixture",AccessToken="fixture",ExpiresAt=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+3600});
        var hash=SHA256.HashData(File.ReadAllBytes(file));using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await using(var server=new DiscordFixtureServer())
            await using(var service=new ProtectionService(vault,server.Prefix,_=>[],()=>Volatile.Read(ref running)!=0))
            {
                await service.ConfigureAsync(new(){ProtectionEnabled=true,ProtectionReleaseDelayMs=0},timeout.Token);
                await service.BeginOwnRecordingAsync(timeout.Token);
                Check(!service.Connected&&!service.OwnsChanges&&server.Connections==0,"Closed Discord admits dictation without RPC or voice changes");
                Check(service.Status.Contains("dictation available"),"Closed state explains dictation remains available");
                await service.EndOwnRecordingAsync(timeout.Token);
                Check(!service.Connected&&!service.OwnsChanges,"Stopping while Discord is closed needs no transport");
                service.Start();await Task.Delay(650,timeout.Token);
                Check(server.Connections==0,"Closed Discord poll avoids reconnect failures and retry backoff");
                await service.BeginOwnRecordingAsync(timeout.Token);Volatile.Write(ref running,1);
                for(var i=0;i<250&&(!service.Connected||!server.State.Muted||!service.OwnsChanges);i++)await Task.Delay(20,timeout.Token);
                Check(service.Connected&&server.State.Muted&&service.OwnsChanges,"Opening Discord during dictation reconnects and protects the retained source");
                await service.EndOwnRecordingAsync(timeout.Token);
                Check(!server.State.Muted&&!service.OwnsChanges,"Stopping after reconnect restores the acquired mute");
            }
            await using(var service=new ProtectionService(vault,"sona-unavailable-"+Guid.NewGuid().ToString("N")+"-",_=>[],()=>true))
            {
                await service.ConfigureAsync(new(){ProtectionEnabled=true},timeout.Token);var blocked=false;
                try{await service.BeginOwnRecordingAsync(timeout.Token);}catch(IOException){blocked=true;}
                Check(blocked,"Running Discord with unavailable RPC still blocks protected recording");
            }
            await using(var service=new ProtectionService(vault,"sona-unknown-",_=>[],()=>throw new IOException("Unknown process state")))
            {
                await service.ConfigureAsync(new(){ProtectionEnabled=true},timeout.Token);var blocked=false;
                try{await service.BeginOwnRecordingAsync(timeout.Token);}catch(IOException){blocked=true;}
                Check(blocked,"Unknown process state never silently bypasses protection");
            }
            // Discord closed while Sona owns a mute. Nothing is left to restore, so no
            // later dictation may be refused and Quit must be able to finish.
            foreach(var path in new[]{"begin","poll","quit","stop"})
            {
                var ownedServer=new DiscordFixtureServer();var alive=1;
                await using var service=new ProtectionService(vault,ownedServer.Prefix,_=>[],()=>Volatile.Read(ref alive)!=0);
                try
                {
                    await service.ConnectAsync(false,timeout.Token);await service.ConfigureAsync(new(){ProtectionEnabled=true,ProtectionReleaseDelayMs=0},timeout.Token);
                    await service.BeginOwnRecordingAsync(timeout.Token);Check(service.OwnsChanges,$"{path}: an acknowledged fake mute is owned before Discord closes");
                    if(path!="stop")ownedServer.FailRestore=true;
                    if(path=="poll"||path=="quit"){var refused=false;try{await service.EndOwnRecordingAsync(timeout.Token);}catch(IOException){refused=true;}Check(refused&&service.OwnsChanges,$"{path}: a refused restoration stays owned while Discord runs");}
                }
                finally{Volatile.Write(ref alive,0);await ownedServer.DisposeAsync();}
                for(var i=0;i<100&&service.Connected;i++)await Task.Delay(10,timeout.Token);
                if(path=="begin")
                {
                    await service.BeginOwnRecordingAsync(timeout.Token);
                    Check(!service.OwnsChanges&&service.Status.Contains("dictation available"),"A dictation after Discord closed is admitted and owns nothing");
                }
                else if(path=="poll")
                {
                    service.Start();for(var i=0;i<150&&service.OwnsChanges;i++)await Task.Delay(20,timeout.Token);
                    Check(!service.OwnsChanges,"The poll notices that Discord closed and forgets its restoration");
                }
                else if(path=="quit")
                {
                    await service.RestoreForQuitAsync(timeout.Token);
                    Check(!service.OwnsChanges&&service.Status=="Stopped","Quit finishes after Discord closed during a protected session");
                }
                else
                {
                    await service.EndOwnRecordingAsync(timeout.Token);
                    Check(!service.OwnsChanges,"Stopping a dictation after Discord closed ends cleanly");
                }
            }
            // Only a gone process ends the restoration. A lost pipe to a running Discord does not.
            var lost=new DiscordFixtureServer();
            var kept=new ProtectionService(vault,lost.Prefix,_=>[],()=>true);
            try
            {
                await kept.ConnectAsync(false,timeout.Token);await kept.ConfigureAsync(new(){ProtectionEnabled=true,ProtectionReleaseDelayMs=0},timeout.Token);
                await kept.BeginOwnRecordingAsync(timeout.Token);
            }
            finally{await lost.DisposeAsync();}
            for(var i=0;i<100&&kept.Connected;i++)await Task.Delay(10,timeout.Token);
            var pending=false;try{await kept.RestoreForQuitAsync(timeout.Token);}catch(IOException){pending=true;}
            Check(pending&&kept.OwnsChanges,"A running Discord with a lost pipe keeps the restoration pending");
            try{await kept.DisposeAsync();}catch(IOException){}
            Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(file))),"Checks preserve saved encrypted setup");
        }
        finally{File.Delete(file);Directory.Delete(root);}
        return count;
    }

}
