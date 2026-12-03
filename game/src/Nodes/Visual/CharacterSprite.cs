using System.Collections.Generic;
using Game.Core.Animation;
using Game.Data;
using Godot;

namespace Game.Nodes.Visual;

/// <summary>
/// Draws a Gridwright character (8 directions, idle / walk / run / attack / hurt / death) from a
/// <see cref="CharacterSpriteData"/>, with its feet point on this node's origin, plus a flat shadow under the feet.
/// The owner calls <see cref="Display"/> every physics frame with a <see cref="CharacterPose"/> and a facing index;
/// which animation and frame to show is decided by the engine-free <see cref="CharacterAnimator"/>.
/// Each animation PNG is used as one texture with Hframes = frames and Vframes = 8 (one row per direction).
/// </summary>
public partial class CharacterSprite : Node2D
{
    [Export] public CharacterSpriteData? Data { get; set; }

    /// <summary>Shadow z_index relative to the character: under everything that stands on the ground.</summary>
    [Export(PropertyHint.Range, "-20,0,1")] public int ShadowZ { get; set; } = -5;

    public CharacterSheet? Sheet { get; private set; }
    public CharacterAnimator? Animator { get; private set; }
    public float HeadHeight => Data?.HeadHeight ?? 40f;
    public bool IsReady => Sheet != null;

    private Sprite2D? _body;
    private Sprite2D? _shadow;
    private readonly Dictionary<string, Texture2D> _textures = new();
    private string _shownAnim = "";

    // Parsed sheets are shared by every character using the same JSON (e.g. all bandits).
    private static readonly Dictionary<string, CharacterSheet> SheetCache = new();

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        if (Data != null) Setup(Data);
    }

    /// <summary>
    /// (Re)builds the sprite for <paramref name="data"/>; called from _Ready with <see cref="Data"/>, or by the owner to
    /// swap the look at runtime (e.g. an enemy whose EnemyData names a different character). Null clears it.
    /// </summary>
    public void Setup(CharacterSpriteData? data)
    {
        Data = data;
        _body?.QueueFree();
        _shadow?.QueueFree();
        _body = null;
        _shadow = null;
        _textures.Clear();
        _shownAnim = "";
        Sheet = null;
        Animator = null;
        if (data == null || string.IsNullOrEmpty(data.SheetJson))
        {
            GD.PushWarning($"{Name}: CharacterSprite has no CharacterSpriteData/SheetJson.");
            return;
        }
        Sheet = LoadSheet(data.SheetJson);
        if (Sheet == null) return;

        string dir = data.SheetJson.GetBaseDir();
        foreach (SheetAnimation a in Sheet.Animations.Values)
        {
            var tex = GD.Load<Texture2D>($"{dir}/{a.Image}");
            if (tex != null) _textures[a.Name] = tex;
            else GD.PushWarning($"{Name}: missing sheet {dir}/{a.Image}.");
        }

        Animator = new CharacterAnimator(Sheet)
        {
            MinPlaybackScale = data.MinPlaybackScale,
            MaxPlaybackScale = data.MaxPlaybackScale,
            RunThreshold = data.RunThreshold,
        };

        if (data.Shadow != null)
        {
            _shadow = new Sprite2D
            {
                Name = "Shadow",
                Texture = data.Shadow,
                Centered = true, // Gridwright's shadow anchor is its middle
                Modulate = new Color(1, 1, 1, data.ShadowOpacity),
                ZIndex = ShadowZ,
            };
            AddChild(_shadow);
        }
        _body = new Sprite2D
        {
            Name = "Body",
            Centered = false,
            Offset = new Vector2(-Sheet.Anchor.X, -Sheet.Anchor.Y), // feet point on the origin
            Vframes = Mathf.Max(1, Sheet.Rows.Count),
        };
        AddChild(_body);
        Display(0f, new CharacterPose(false, false, Core.Combat.AttackPhase.None, 0f, 0f), 2);
    }

    /// <summary>Advances the animation by <paramref name="dt"/> and shows the right frame for the facing (0 E ... 7 NE).</summary>
    public void Display(float dt, CharacterPose pose, int facingIndex)
    {
        if (Animator == null || Sheet == null || _body == null) return;
        AnimFrame f = Animator.Update(dt, pose);
        if (!_textures.TryGetValue(f.Animation, out Texture2D? tex) || Sheet.Get(f.Animation) is not { } anim) return;
        if (_shownAnim != f.Animation)
        {
            _shownAnim = f.Animation;
            _body.Frame = 0;
            _body.Texture = tex;
            _body.Hframes = Mathf.Max(1, anim.Frames);
            _body.Vframes = Mathf.Max(1, Sheet.Rows.Count);
        }
        _body.Frame = Sheet.RowForFacing(facingIndex) * _body.Hframes + Mathf.Clamp(f.Frame, 0, _body.Hframes - 1);
    }

    /// <summary>Restarts the current one-shot animation next update (e.g. hurt again while already hurt).</summary>
    public void Restart() => Animator?.Restart();

    /// <summary>Tint of the body only (not the shadow), e.g. an attack telegraph.</summary>
    public void SetTint(Color c)
    {
        if (_body != null) _body.SelfModulate = c;
    }

    private CharacterSheet? LoadSheet(string path)
    {
        if (SheetCache.TryGetValue(path, out CharacterSheet? cached)) return cached;
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"{Name}: cannot open character sheet '{path}' ({FileAccess.GetOpenError()}).");
            return null;
        }
        try
        {
            CharacterSheet sheet = CharacterSheet.Parse(file.GetAsText());
            SheetCache[path] = sheet;
            return sheet;
        }
        catch (System.FormatException e)
        {
            GD.PushError($"{Name}: {path}: {e.Message}");
            return null;
        }
    }
}
