using System;
using System.Collections.Generic;
using System.Linq;

sealed record Component(string Kind,double Width,double Height,string[] Variants,
    string[] Inputs,bool Passive=false,bool File=false)
{
    internal static readonly Dictionary<string,Component> All=new Component[]
    {
        new("Clock",.22,.3,[],[]),
        new("Focus",.22,.3,[],[]),
        new("Artwork",.22,.3,[],[],true,true),
        new("Music",.32,.24,["Expanded","Compact","Cover"],[]),
        new("Visualizer",1,.18,["Bars","Wave","Ring"],[],true),
        new("Companion",.22,.3,[],[],true,true),
        new("Text",.24,.09,["Regular","Bold","Italic"],
            ["Time","Hour","Minute","Date","Weekday","Month","Year","Track","Artist","Focus"],true),
        new("Shape",.15,.2,["Panel","Oval","Bloom","Star","Outline","Stripes"],[],true),
        new("Dial",.2,.36,["Analog","Ring","Segments","Needle","Grooves"],
            ["Day elapsed","Hour elapsed","Playback","Focus","Volume"],true)
    }.ToDictionary(c=>c.Kind);

    public Item Create(int minutes)=>new()
    {
        Kind=Kind,Visible=!File,W=Width,H=Height,X=(1-Width)/2,Y=Kind=="Visualizer"?1-Height:(1-Height)/2,
        OwnMinutes=Kind=="Focus"?minutes:null
    };
    public bool Supports(Item item)=>(item.Variant=="Default" || Variants.Skip(1).Contains(item.Variant)) &&
        (item.Input=="" || (Inputs.Contains(item.Input) && (Kind!="Dial" || item.Variant is "Ring" or "Segments" or "Needle")));
}
