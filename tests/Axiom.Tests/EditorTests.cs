using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

public class EditorTests
{
    private static readonly Dictionary<string, BakedModel> Models = new() { ["crate"] = Repo.Crate, ["lantern"] = Repo.Lantern };

    private static WorldEditor NewEditor() => new(new WorldMap());

    private static void Raise(WorldEditor editor, float x, float z, float seconds = 1)
    {
        editor.Begin();
        for (int i = 0; i < seconds * 60; i++) editor.Stroke(Brush.Raise, new(x, z), 6, 1, 1 / 60f);
        editor.End();
    }

    [Fact]
    public void A_stroke_raises_the_ground_and_undo_restores_it_exactly()
    {
        var editor = NewEditor();
        var terrain = editor.Map.Terrain;
        // On a corner where four chunks meet.
        float before = terrain.Height(64, 64), outside = terrain.Height(71, 64);
        Raise(editor, 64, 64);
        Assert.InRange(terrain.Height(64, 64) - before, 4.5f, 5.5f);
        Assert.Equal(outside, terrain.Height(71, 64));
        Assert.Superset(new HashSet<(int, int)> { (0, 0), (1, 0), (0, 1), (1, 1) }, editor.Changed);
        float raised = terrain.Height(64, 64);

        editor.Undo();
        Assert.Equal(before, terrain.Height(64, 64));
        Assert.Empty(terrain.Edits.Tiles);
        editor.Redo();
        Assert.Equal(raised, terrain.Height(64, 64));
        Assert.False(editor.CanRedo);
    }

    [Fact]
    public void Flatten_and_smooth_do_what_they_say()
    {
        var editor = NewEditor();
        var terrain = editor.Map.Terrain;
        float Bumpiness() => Enumerable.Range(-3, 7).Sum(i => MathF.Abs(
            terrain.Height(200 + i, 0) * 2 - terrain.Height(199 + i, 0) - terrain.Height(201 + i, 0)));
        for (int i = 0; i < 20; i++) editor.Stroke(Brush.Raise, new(200, 0), 2, 1, 1 / 60f);
        float bumpy = Bumpiness();
        for (int i = 0; i < 120; i++) editor.Stroke(Brush.Smooth, new(200, 0), 8, 1, 1 / 60f);
        Assert.True(Bumpiness() < bumpy * 0.4f);
        for (int i = 0; i < 240; i++) editor.Stroke(Brush.Flatten, new(200, 0), 8, 1, 1 / 60f, target: 3);
        Assert.InRange(terrain.Height(202, 1), 2.95f, 3.05f);
    }

    [Fact]
    public void Paint_mixes_within_its_limits_and_can_be_removed()
    {
        var editor = NewEditor();
        void Apply(Brush brush, Paint paint, int times)
        {
            for (int i = 0; i < times; i++) editor.Stroke(brush, new(10, 10), 5, 1, 1 / 60f, paint: paint);
        }
        ulong Now() => editor.Map.Terrain.Edits.PaintAt(10, 10);
        Apply(Brush.Paint, Paint.Sand, 60);
        Assert.Equal(255ul << 16, Now());
        Apply(Brush.Paint, Paint.Earth, 5);
        ulong mix = Now();
        Assert.InRange((mix & 255) + (mix >> 8 & 255) + (mix >> 16 & 255) + (mix >> 24), 250ul, 255ul);
        Assert.True((mix & 255) > 0);
        Apply(Brush.Unpaint, default, 60);
        Assert.Equal(0ul, Now());
    }

    [Fact]
    public void Things_and_cleared_trees_can_be_undone_together()
    {
        var editor = NewEditor();
        var tree = Scenery.ForChunk(editor.Map.Terrain, 2, 1)[0];
        editor.Begin();
        editor.Clear(tree.Cell);
        int id = editor.Add(new("crate", 1, 2));
        editor.End();
        Assert.DoesNotContain(tree, editor.Map.SceneryIn(2, 1));
        editor.Set(id, editor.Map.Things[id] with { X = 5 });
        editor.Undo();
        Assert.Equal(1, editor.Map.Things[id].X);
        editor.Undo();
        Assert.Empty(editor.Map.Things);
        Assert.Contains(tree, editor.Map.SceneryIn(2, 1));
    }

    [Fact]
    public void Taking_over_a_tree_and_dragging_it_is_one_undo()
    {
        var editor = NewEditor();
        var tree = Scenery.ForChunk(editor.Map.Terrain, 2, 1)[0];
        editor.Begin();
        int id = editor.TakeOver(tree.Cell, new(tree.Model, tree.Position.X, tree.Position.Z));
        for (int i = 0; i < 10; i++) editor.Set(id, editor.Map.Things[id] with { Scale = 1 + i * 0.1f });
        editor.End();
        editor.Undo();
        Assert.False(editor.CanUndo);
        Assert.Empty(editor.Map.Things);
        Assert.Contains(tree, editor.Map.SceneryIn(2, 1));
    }

    [Fact]
    public void The_unsaved_mark_follows_undo()
    {
        var editor = NewEditor();
        Assert.False(editor.Unsaved);
        editor.Add(new("crate", 0, 0));
        Assert.True(editor.Unsaved);
        editor.MarkSaved();
        Assert.False(editor.Unsaved);
        editor.Undo();
        Assert.True(editor.Unsaved);
        editor.Redo();
        Assert.False(editor.Unsaved);
    }

    [Fact]
    public void A_saved_world_comes_back_the_same()
    {
        var editor = NewEditor();
        var map = editor.Map;
        (map.Name, map.Hour, map.Start) = ("test", 6.5f, new(12.5f, -3));
        Raise(editor, -10, 70, 0.4f);
        for (int i = 0; i < 9; i++) editor.Stroke(Brush.Paint, new(-10, 70), 4, 1, 1 / 60f, paint: Paint.Meadow);
        editor.Add(new("crate", 1.5f, -2.25f, 0.3f, 45, 1.5f, true));
        editor.Add(new("pine", -8, 3));
        editor.Clear((-3, 17));

        string path = Path.Combine(Path.GetTempPath(), $"axiom-{Guid.NewGuid():N}.world");
        try
        {
            WorldFile.Save(map, path);
            var back = WorldFile.Load(path);
            Assert.Equal(("test", 6.5f, new Vector2(12.5f, -3)), (back.Name, back.Hour, back.Start));
            Assert.Equal(map.Things.Values, back.Things.Values);
            Assert.Equal(map.Cleared, back.Cleared);
            for (int x = -18; x < 0; x++)
            {
                Assert.InRange(back.Terrain.Height(x, 70) - map.Terrain.Height(x, 70), -0.0006f, 0.0006f);
                Assert.Equal(map.Terrain.Edits.PaintAt(x, 71), back.Terrain.Edits.PaintAt(x, 71));
            }
            Assert.Equal(WorldFile.Write(back), WorldFile.Write(WorldFile.Read(WorldFile.Write(back))));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("world a\nthing crate at 1 2", "line 2")]
    [InlineData("h 0 0 5", "after a ground line")]
    [InlineData("ground 0 0\nh 0 60 1 2 3 4 5", "does not fit")]
    [InlineData("banana", "unknown word")]
    public void Damaged_files_say_what_is_wrong(string text, string message) =>
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => WorldFile.Read(text)).Message);

    [Fact]
    public void A_line_of_sight_hits_the_ground()
    {
        var terrain = new Terrain();
        var from = new Vector3(0, terrain.Height(0, 0) + 20, 0);
        var hit = terrain.Hit(from, Vector3.Normalize(new(1, -0.5f, 0.3f)));
        Assert.NotNull(hit);
        Assert.InRange(hit.Value.Y - terrain.Height(hit.Value.X, hit.Value.Z), -0.01f, 0.01f);
        Assert.Null(terrain.Hit(from, Vector3.UnitY));
    }

    [Fact]
    public void The_game_plays_on_the_edited_world()
    {
        var editor = NewEditor();
        editor.Add(new("crate", 0, 4, 0.3f, Loose: true));
        editor.Add(new("crate", 9, 0, 0.3f, Scale: 2));
        using var world = new GameWorld(editor.Map, Models);
        for (int i = 0; i < 60; i++) world.Advance(default);
        float before = world.Player.Position.Y;
        Assert.Single(world.Physics.Loose);

        Raise(editor, 0, 0);
        world.Restart();
        for (int i = 0; i < 60; i++) world.Advance(default);
        Assert.InRange(world.Player.Position.Y - before, 4.5f, 5.5f);

        // The fixed crate is solid: walking into it stops the player.
        world.Restart(new Vector2(9, -4));
        for (int i = 0; i < 180; i++) world.Advance(new(new(0, 0, 2)));
        Assert.InRange(world.Player.Position.Z, -1.6f, -0.6f);
    }

    [Fact]
    public void Use_picks_what_the_view_points_at_whatever_way_the_player_stands()
    {
        var map = new WorldMap();
        map.Things[1] = new("crate", 0, 1.3f, 0.3f, Loose: true);
        map.Things[2] = new("lantern", -1.3f, 0, 0.02f, Loose: true);
        using var world = new GameWorld(map, Models);
        for (int i = 0; i < 30; i++) world.Advance(default);
        world.Advance(new(default, Aim: new(-1, 0, 0)));
        Assert.Equal("lantern", world.InReach?.Name); // the player still faces the crate
        world.Advance(new(default, Aim: new(0, 0, 1)));
        Assert.Equal("crate", world.InReach?.Name);
        world.Advance(new(default, Use: true, Aim: new(-1, 0, 0)));
        Assert.Equal("lantern", world.Carrying?.Name);
        Assert.Null(world.InReach);
    }
}
