using UnityEngine;

/// <summary>What is connected to what. The order is saved in level files: only add to the end.</summary>
public enum LinkKind { Bulb, PhoneBlue, PhonePink, PhoneGreen, Wifi, Fan, Flower, Car, Robot, Rocket }

/// <summary>Look and feel of one kind of connection.</summary>
public class LinkInfo
{
    public string Source;       // sprite of the device the wire starts from
    public string SourceOn;     // sprite once everything is connected
    public string[] Targets;    // sprite names without _off / _on
    public Color Color;
    public string Cheer;        // shown when a target is connected
    public string Sound;

    static LinkInfo Make(string source, string targets, string color, string cheer, string sound, string sourceOn = null)
    {
        ColorUtility.TryParseHtmlString(color, out Color parsed);
        return new LinkInfo
        {
            Source = source, SourceOn = sourceOn ?? source, Targets = targets.Split(','),
            Color = parsed, Cheer = cheer, Sound = sound
        };
    }

    static readonly LinkInfo[] all =
    {
        Make("battery", "bulb", "#FFD93B", "Bright!", "collect"),
        Make("phone1_off", "phone1", "#4DB4FF", "Hello!", "ring", "phone1_on"),
        Make("phone2_off", "phone2", "#FF7DB8", "Hi there!", "ring", "phone2_on"),
        Make("phone3_off", "phone3", "#45E0A8", "What's up?", "ring", "phone3_on"),
        Make("router", "laptop,tv", "#7DF0FF", "Online!", "collect"),
        Make("socket", "fan", "#FFFFFF", "Whoosh!", "collect"),
        Make("tap", "flower", "#4CC9FF", "Bloom!", "water"),
        Make("charger", "car", "#8CFF5E", "Charged!", "collect"),
        Make("robot1_off", "robot2", "#FF9ED2", "Friends!", "ring", "robot1_on"),
        Make("button", "rocket", "#FF8A3D", "Lift off!", "rocket")
    };

    public static LinkInfo Of(LinkKind kind) => all[(int)kind];
}
