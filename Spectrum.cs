using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Dsp;
using NAudio.Wave;

sealed partial class Spectrum : IDisposable
{
    internal const double SilencePeak=.0001;
    readonly Complex[] fft=new Complex[1024];
    readonly float[] samples=new float[1024], levels=new float[512];
    readonly DispatcherTimer paint=new();
    readonly object gate=new();
    WasapiLoopbackCapture? capture;
    long last;
    int count, channels;
    bool queued;
    public string Status {get;private set;}="Opening";
    public bool Active => capture!=null;
    public int SampleRate { get; private set; }=48000;
    public int Frames {get;private set;}
    public Action<float[],float[]>? Frame;
    public Action<string>? Error;

    internal void Analyze(float[] input,float[] output)
    {
        for(int i=0;i<fft.Length;i++)
            fft[i]=new Complex{X=input[i]*(float)FastFourierTransform.HannWindow(i,fft.Length)};
        FastFourierTransform.FFT(true,10,fft);
        for(int i=0;i<output.Length;i++)
            output[i]=MathF.Sqrt(fft[i].X*fft[i].X+fft[i].Y*fft[i].Y);
    }
    public void Start(bool motion)
    {
        paint.Interval=TimeSpan.FromMilliseconds(motion?33:200);
        paint.Tick+=Render;
        try
        {
            var device=capture=new WasapiLoopbackCapture();
            var format=device.WaveFormat;
            Status=format.ToString();
            channels=format.Channels;
            SampleRate=format.SampleRate;
            // Retain WASAPI's native channel mask, especially for 7.1 and spatial outputs.
            if(format.Encoding!=WaveFormatEncoding.IeeeFloat || format.BitsPerSample!=32)
                throw new NotSupportedException("Expected float mix format");
            device.DataAvailable+=Receive;
            device.RecordingStopped+=(_,e)=>paint.Dispatcher.InvokeAsync(()=>{
                if(capture==device){Status+=$" stopped {e.Exception?.GetType().Name} {e.Exception?.HResult:X}";Dispose();Error?.Invoke("Output changed · hide and show to retry");}
            });
            device.StartRecording();
        }
        catch(Exception ex) when(ex is COMException or InvalidOperationException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        {
            Status+=$" start {ex.GetType().Name} {ex.HResult:X}";Dispose();Error?.Invoke("Audio output unavailable");
        }
    }
    void Receive(object? sender,WaveInEventArgs e)
    {
        var data=MemoryMarshal.Cast<byte,float>(e.Buffer.AsSpan(0,e.BytesRecorded));
        lock(gate)
        {
            if(capture==null)return;
            int n=Math.Min(samples.Length,data.Length/channels);
            if(n==0)return;
            Array.Copy(samples,n,samples,0,samples.Length-n);
            float peak=0;
            for(int i=0;i<n;i++)
            {
                float value=0;
                for(int j=0;j<channels;j++)value+=data[data.Length-(n-i)*channels+j];
                value=float.IsFinite(value)?Math.Clamp(value/Math.Min(channels,2),-1,1):0;
                samples[samples.Length-n+i]=value;
                peak=Math.Max(peak,Math.Abs(value));
            }
            if(peak<=SilencePeak)return;
            last=Environment.TickCount64;
            count++;
            if(queued)return;
            queued=true;
        }
        paint.Dispatcher.InvokeAsync(()=>{if(capture!=null)paint.Start();});
    }
    readonly float[] block=new float[1024];
    void Render(object? sender,EventArgs e)
    {
        bool quiet;
        lock(gate)
        {
            quiet=Environment.TickCount64-last>280;
            if(quiet){paint.Stop();queued=false;}
            else if(count==0)return;
            count=0;
            samples.CopyTo(block,0);
        }
        if(quiet){Array.Clear(block);Array.Clear(levels);}
        else Analyze(block,levels);
        Frames++;
        Frame?.Invoke(levels,block);
    }
    public void Dispose()
    {
        paint.Stop();
        paint.Tick-=Render;
        var device=capture;
        lock(gate){capture=null;Array.Clear(samples);}
        Array.Clear(block);
        Array.Clear(levels);
        Array.Clear(fft);
        if(device!=null)
        {
            device.DataAvailable-=Receive;
            device.Dispose();
        }
    }
}

sealed partial class AudioShape : FrameworkElement
{
    Item item=null!;
    Brush fill=Brushes.White;
    readonly float[] values=new float[512];
    double referencePeak;
    long lastFrame;
    int size;
    public void Configure(Item source,Brush color)
    {
        item=source;fill=color;
        ringPen=new Pen(color,source.Thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        InvalidateVisual();
    }
    public void Update(float[] bins,float[] wave,int sampleRate=48000)
    {
        bool ring=item.Variant=="Ring";
        double length=ring?Math.Min(ActualWidth,ActualHeight)*1.7:ActualWidth;
        size=Math.Clamp((int)(length/(item.Thickness+item.Gap)),8,values.Length);
        double peak=0;
        foreach(float sample in wave)peak=Math.Max(peak,Math.Abs(sample));
        if(peak<=Spectrum.SilencePeak)
        {
            Array.Clear(values);
            referencePeak=0;
            InvalidateVisual();
            return;
        }
        // Keep the beat dynamics, but recover faster after a large volume drop.
        long now=Environment.TickCount64;
        double halfLife=peak*2<referencePeak?220:1600;
        referencePeak=Math.Max(peak,referencePeak*Math.Pow(.5,(now-lastFrame)/halfLife));
        lastFrame=now;
        // Fade out near the capture threshold so noise can't fill the display.
        double sensitivity=item.Sensitivity*Math.Min(1,(peak/Spectrum.SilencePeak-1)/4);
        double upper=Math.Min(bins.Length-1,16000d*wave.Length/sampleRate);
        double step=(Math.Sqrt(upper)-1)/size;
        for(int i=0;i<size;i++)
        {
            double v;
            if(item.Variant=="Wave")
            {
                int start=i*wave.Length/size,end=(i+1)*wave.Length/size;
                v=0;
                for(int j=start;j<end;j++)v=Math.Max(v,Math.Abs(wave[j]));
                v/=referencePeak*1.15;
            }
            else
            {
                double edge=1+i*step;
                double bin=edge*edge;
                int k=(int)bin;
                double magnitude=bins[k]+(bins[k+1]-bins[k])*(bin-k);
                int end=Math.Min(bins.Length-1,(int)((edge+step)*(edge+step)));
                for(int j=k+1;j<=end;j++)magnitude=Math.Max(magnitude,bins[j]);
                v=Math.Sqrt(3*magnitude/referencePeak);
            }
            double target=Math.Clamp(v*sensitivity,0,1);
            double inertia=item.Smoothing*(target>values[i] ? .3 : 1);
            values[i]=(float)(values[i]*inertia+target*(1-inertia));
        }
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(size==0)return;
        double w=ActualWidth,h=ActualHeight,r=Math.Min(w,h)/2;
        double step=w/size,thick=Math.Min(step,item.Thickness);
        for(int i=0;i<size;i++)
        {
            double level=values[i]*item.GainHeight;
            if(level<.001)continue;
            if(item.Variant=="Ring")
            {
                double a=Math.Tau*i/size;
                var direction=new Vector(Math.Sin(a),-Math.Cos(a));
                var center=new Point(w/2,h/2);
                dc.DrawLine(ringPen!,center+direction*(r*.5),center+direction*(r*(.5+.43*level)));
            }
            else
            {
                double height=Math.Max(1,level*h);
                dc.DrawRoundedRectangle(fill,null,new Rect((i+.5)*step-thick/2,
                    item.Variant=="Wave"?(h-height)/2:h-height,thick,height),thick/2,thick/2);
            }
        }
    }
    Pen? ringPen;
}
