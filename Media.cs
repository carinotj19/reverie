using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

partial class Studio
{
    Player? player;
    Spectrum? spectrum;
    bool reduced,probe;
    string? coveredDisplay;
    internal Track Song => player?.Now??new();
    internal void Transport(string action,double fraction)=>player?.Send(action,fraction);
    void SyncMedia(bool suspended,string? covered)
    {
        coveredDisplay=covered;
        bool Eligible(Tile t)=>!suspended && t.Monitor!=covered;
        bool audio=tiles.Any(t=>Eligible(t)&&(t.Shape!=null||t.Item.Input=="Volume"));
        bool music=tiles.Any(t=>Eligible(t)&&(t.Card!=null||t.Item.Input is "Track" or "Artist" or "Playback"));
        bool limitMotion=!SystemParameters.ClientAreaAnimation||tiles.Any(t=>Eligible(t)&&(t.Shape!=null||t.Item.Input=="Volume")&&!t.StyleData.Motion);
        if(!music){player?.Dispose();player=null;}
        else if(player==null && (!Testing||probe))
        {
            player=new Player(UpdateSong);
            Dispatcher.InvokeAsync(player.Start);
        }
        if(player!=null)player.HasCard=tiles.Any(t=>Eligible(t)&&t.Card!=null);
        if(!audio || reduced!=limitMotion){spectrum?.Dispose();spectrum=null;}
        reduced=limitMotion;
        if(audio && spectrum==null && (!Testing||probe))
        {
            spectrum=new Spectrum{Frame=DrawAudio,Error=message=>{
                foreach(var t in tiles.Where(t=>(t.Shape!=null||t.Item.Input=="Volume")))t.AudioError(message);
                if(editing)Tip.Text=message;
            }};
            spectrum.Start(!reduced);
        }
    }
    void UpdateSong(Track song)
    {
        foreach(var tile in tiles)
            if(tile.Monitor!=coveredDisplay)
            {
                tile.Card?.Display(song,tile.Theme,tile.Item);
                if(tile.Item.Input is "Track" or "Artist" or "Playback")
                    tile.Drawing?.Update(DateTimeOffset.Now,song,Timer,0);
            }
    }
    void DrawAudio(float[] bins,float[] waveform)
    {
        double level=0;
        foreach(float sample in waveform)level+=sample*sample;
        level=Math.Min(1,Math.Sqrt(level/waveform.Length)*3);
        foreach(var tile in tiles)
        {
            if(tile.Monitor==coveredDisplay)continue;
            tile.Shape?.Update(bins,waveform,spectrum?.SampleRate??48000);
            if(tile.Item.Input=="Volume")
                tile.Drawing?.Update(DateTimeOffset.Now,Song,Timer,tile.Level=level);
        }
    }
}

partial class Tile
{
    internal MusicCard? Card;
    internal AudioShape? Shape;
    internal void AudioError(string message)
    {
        Face.Children.Add(new System.Windows.Controls.TextBlock {Text=message,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
    }
    void MediaLook(Look look)
    {
        Card?.Display(studio.Song,look,Item,true);
        if(Shape==null)return;
        var accent=Paint(look.Accent);
        Brush brush=Item.Gradient?new LinearGradientBrush(accent.Color,Paint(look.Ink).Color,90):accent;
        brush.Opacity=look.Opacity;
        Shape.Configure(Item,brush);
    }
}
