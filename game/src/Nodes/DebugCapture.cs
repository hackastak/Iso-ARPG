using System.Globalization;
using Game.Core;
using Godot;

namespace Game.Nodes;

/// <summary>
/// Developer tool for visual checks (needs a real window, so not --headless). Does nothing unless launched with
/// user args, e.g.
///   Godot --path game res://scenes/levels/TestLevel.tscn -- --shot=/tmp/a.png --at=14.5,9.2 --zoom=2 --nav --frames=20
/// --shot=PATH   save the viewport to PATH and quit
/// --at=GX,GY    put the player at this (fractional) grid coordinate first
/// --zoom=Z      camera zoom
/// --frames=N    frames to wait before capturing (default 20)
/// </summary>
public partial class DebugCapture : Node
{
    [Export] public Node2D? Player { get; set; }
    [Export] public Camera2D? Camera { get; set; }

    public override async void _Ready()
    {
        string? shot = null, at = null, zoom = null, frames = null;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            else if (a.StartsWith("--at=")) at = a[5..];
            else if (a.StartsWith("--zoom=")) zoom = a[7..];
            else if (a.StartsWith("--frames=")) frames = a[9..];
        }
        if (shot == null) return;

        // Let LevelBuilder (the parent) finish _Ready first.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        int frameCount;
        try
        {
            if (at != null && Player != null)
            {
                string[] p = at.Split(',');
                var w = IsoMath.GridToScreen(new System.Numerics.Vector2(
                    float.Parse(p[0], CultureInfo.InvariantCulture),
                    float.Parse(p[1], CultureInfo.InvariantCulture)));
                Player.GlobalPosition = new Vector2(w.X, w.Y);
            }
            if (zoom != null && Camera != null)
            {
                float z = float.Parse(zoom, CultureInfo.InvariantCulture);
                if (Camera is CameraRig rig) rig.SetZoomImmediate(z);
                else Camera.Zoom = new Vector2(z, z);
            }
            Camera?.ResetSmoothing();
            frameCount = frames != null ? int.Parse(frames, CultureInfo.InvariantCulture) : 20;
        }
        catch (System.Exception e)
        {
            GD.PushError($"DebugCapture: bad arguments: {e.Message}");
            GetTree().Quit(1);
            return;
        }

        for (int i = 0; i < frameCount; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Image img = GetViewport().GetTexture().GetImage();
        Error err = img.SavePng(shot);
        GD.Print($"DebugCapture: saved {shot} ({img.GetWidth()}x{img.GetHeight()}) err={err}");
        GetTree().Quit();
    }
}
