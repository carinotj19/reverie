using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

sealed record Track(string Title="Nothing playing",string Artist="Open a media app",BitmapSource? Cover=null,
    string? Accent=null,bool Playing=false,bool Toggle=false,bool Previous=false,bool Next=false,bool Seek=false,
    double Position=0,double Length=0,float? Volume=null,bool Muted=false);

sealed class Player(Action<Track> notify) : IDisposable
{
    readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer progress=new(){Interval=TimeSpan.FromSeconds(1)};
    Manager? manager;
    Session? current;
    internal const int CoverLimit=2048;
    AudioSessionControl? mixer;
    long nextLookup,lastAdjustment;
    public bool HasCard
    {
        get;
        set
        {
            if(field==value)return;
            field=value;
            if(current!=null)Playback();
        }
    }
    int revision;
    bool closed;
    public Track Now { get; private set; }=new();
    public bool Connected => current!=null;
    public bool Ready => manager!=null;
    public async void Start()
    {
        if(closed)return;
        progress.Tick+=(_,_)=>Playback();
        try
        {
            var source=await Manager.RequestAsync();
            if(closed)return;
            manager=source;
            manager.CurrentSessionChanged+=Changed;
            Attach();
        }
        catch(Exception){Unavailable();}
    }
    void Changed(Manager sender,CurrentSessionChangedEventArgs args)=>dispatcher.InvokeAsync(Attach);
    void Info(Session sender,MediaPropertiesChangedEventArgs args)=>dispatcher.InvokeAsync(Metadata);
    void State(Session sender,PlaybackInfoChangedEventArgs args)=>dispatcher.InvokeAsync(Playback);
    void Position(Session sender,TimelinePropertiesChangedEventArgs args)=>dispatcher.InvokeAsync(Playback);
    void Unavailable()
    {
        progress.Stop();
        ReleaseMixer();
        if(!closed)notify(Now=new("Session unavailable","Reconnect the media app"));
    }
    void Detach()
    {
        revision++;
        ReleaseMixer();
        progress.Stop();
        if(current==null)return;
        current.MediaPropertiesChanged-=Info;
        current.PlaybackInfoChanged-=State;
        current.TimelinePropertiesChanged-=Position;
        current=null;
    }
    void Attach()
    {
        if(closed)return;
        try
        {
            Detach();
            current=manager?.GetCurrentSession();
            notify(Now=new());
            if(current==null)return;
            current.MediaPropertiesChanged+=Info;
            current.PlaybackInfoChanged+=State;
            current.TimelinePropertiesChanged+=Position;
            Metadata();
        }
        catch(Exception){Unavailable();}
    }
    async void Metadata()
    {
        if(current==null)return;
        int id=++revision;
        try
        {
            var info=await current.TryGetMediaPropertiesAsync();
            if(id!=revision)return;
            Now=new(string.IsNullOrWhiteSpace(info.Title)?"Unknown track":info.Title,info.Artist);
            Playback();
            if(info.Thumbnail==null)return;
            using var stream=await info.Thumbnail.OpenReadAsync();
            var size=stream.Size;
            if(id!=revision||size is 0 or > 8_388_608)return;
            using var reader=new Windows.Storage.Streams.DataReader(stream);
            if(await reader.LoadAsync((uint)size)!=size || id!=revision)return;
            var bytes=new byte[(int)size];
            reader.ReadBytes(bytes);
            using var data=new MemoryStream(bytes,false);
            var bitmap=Preset.Decode(data,CoverLimit);
            notify(Now=Now with {Cover=bitmap,Accent=Preset.Sample(bitmap)});
        }
        catch(Exception){if(id==revision && Now.Title=="Nothing playing")Unavailable();}
    }
    void Playback()
    {
        if(current==null)return;
        try
        {
            var state=current.GetPlaybackInfo();
            var controls=state.Controls;
            var timeline=current.GetTimelineProperties();
            var playing=state.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double length=Math.Max(0,(timeline.EndTime-timeline.StartTime).TotalSeconds);
            double pos=(timeline.Position-timeline.StartTime).TotalSeconds;
            if(playing && timeline.LastUpdatedTime!=default)
                pos+=Math.Max(0,(DateTimeOffset.UtcNow-timeline.LastUpdatedTime).TotalSeconds)*(state.PlaybackRate??1);
            progress.IsEnabled=playing&&(length>0||HasCard);
            var next=Now with {Playing=playing,Toggle=playing?controls.IsPauseEnabled:controls.IsPlayEnabled,
                Previous=controls.IsPreviousEnabled,Next=controls.IsNextEnabled,Seek=controls.IsPlaybackPositionEnabled&&length>0,
                Length=length,Position=Math.Clamp(pos,0,length)};
            next=WithVolume(next,current.SourceAppUserModelId);
            if(Now!=next)notify(Now=next);
        }
        catch(Exception){Unavailable();}
    }
    [DllImport("kernel32.dll")]
    static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetApplicationUserModelId(Microsoft.Win32.SafeHandles.SafeProcessHandle process,ref uint length,StringBuilder id);

    internal static bool Matches(string id,string name)=>id.Equals(name,StringComparison.OrdinalIgnoreCase) ||
        id.Equals(name+".exe",StringComparison.OrdinalIgnoreCase);
    static bool Owns(string id,uint pid)
    {
        if(pid==0)return false;
        try
        {
            if(!id.Contains('!'))
            {
                using var process=Process.GetProcessById((int)pid);
                return Matches(id,process.ProcessName);
            }
            using var handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            uint size=256;
            var app=new StringBuilder((int)size);
            return !handle.IsInvalid && GetApplicationUserModelId(handle,ref size,app)==0 && id==app.ToString();
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return false;}
    }
    void ReleaseMixer()
    {
        mixer?.Dispose();
        mixer=null;
        nextLookup=0;
    }
    void FindMixer(string id)
    {
        ReleaseMixer();
        nextLookup=Environment.TickCount64+4000;
        using var devices=new MMDeviceEnumerator();
        using var output=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var list=output.AudioSessionManager.Sessions;
        for(int i=0;i<list.Count;i++)
        {
            var candidate=list[i];
            try
            {
                if(candidate.State!=AudioSessionState.AudioSessionStateActive || candidate.IsSystemSoundsSession ||
                    !Owns(id,candidate.GetProcessID))continue;
                // Two active sessions from one browser cannot be mapped to a particular tab.
                if(mixer!=null){mixer.Dispose();mixer=null;return;}
                mixer=candidate;
            }
            finally {if(candidate!=mixer)candidate.Dispose();}
        }
    }
    Track WithVolume(Track track,string appId,string? command=null,double fraction=0)
    {
        try
        {
            if(!HasCard || string.IsNullOrEmpty(appId))ReleaseMixer();
            else
            {
                if(mixer!=null && mixer.State!=AudioSessionState.AudioSessionStateActive)ReleaseMixer();
                // Recheck the output and session at the start of a gesture, not on every drag event.
                long now=Environment.TickCount64;
                if(now>=nextLookup || (command!=null && now-lastAdjustment>400))FindMixer(appId);
                if(command!=null)lastAdjustment=now;
                if(mixer!=null)
                {
                    var volume=mixer.SimpleAudioVolume;
                    if(command=="Mute")volume.Mute=!volume.Mute;
                    if(command=="Volume" && double.IsFinite(fraction))volume.Volume=(float)Math.Clamp(fraction,0,1);
                    return track with {Volume=volume.Volume,Muted=volume.Mute};
                }
            }
        }
        catch(Exception){ReleaseMixer();nextLookup=Environment.TickCount64+4000;}
        return track with {Volume=null,Muted=false};
    }
    public async void Send(string command,double fraction=0)
    {
        var session=current;
        if(session==null)return;
        try
        {
            bool ok=false;
            switch(command)
            {
                case "Volume" or "Mute":
                    if(Now.Volume.HasValue && manager?.GetCurrentSession()?.SourceAppUserModelId==session.SourceAppUserModelId)
                        notify(Now=WithVolume(Now,session.SourceAppUserModelId,command,fraction));
                    return;
                case "Previous" when Now.Previous: ok=await session.TrySkipPreviousAsync();break;
                case "Next" when Now.Next: ok=await session.TrySkipNextAsync();break;
                case "Toggle" when Now.Toggle: ok=Now.Playing?await session.TryPauseAsync():await session.TryPlayAsync();break;
                case "Seek" when Now.Seek:
                    var t=session.GetTimelineProperties();
                    var target=t.StartTime+TimeSpan.FromSeconds(Math.Clamp(fraction,0,1)*Now.Length);
                    if(t.MaxSeekTime>t.MinSeekTime)target=TimeSpan.FromTicks(Math.Clamp(target.Ticks,t.MinSeekTime.Ticks,t.MaxSeekTime.Ticks));
                    ok=await session.TryChangePlaybackPositionAsync(target.Ticks);
                    break;
            }
            if(session==current && !ok)notify(Now with { Artist="Control unavailable" });
        }
        catch(Exception){if(session==current)Unavailable();}
    }
    public void Dispose()
    {
        closed=true;
        if(manager!=null)manager.CurrentSessionChanged-=Changed;
        Detach();
    }
}
