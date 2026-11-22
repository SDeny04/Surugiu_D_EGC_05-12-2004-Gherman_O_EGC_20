using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// Scenă dedicată pentru mașina cu transformare ierarhică (P5* / TODO 6.6):
///  - Corpul mașinii este obiectul părinte, deplasabil în plan cu W A S D sau Săgeți.
///  - Cabina, cele 4 roți și farurile sunt copii direcți ai mașinii (se mișcă odată cu ea).
///  - Un pivot fără formă (Mesh = null) este atașat ca și copil al mașinii și se rotește continuu (Spin).
///  - Sfera orbitală este copilul pivotului: se rotește în jurul mașinii și o urmărește oriunde se deplasează.
/// </summary>
public sealed class CarScene : Scene
{
    public const string ActionLeft = "stânga";
    public const string ActionRight = "dreapta";
    public const string ActionForward = "înainte";
    public const string ActionBack = "înapoi";
    public const string ActionRestart = "repornește poziția";

    private const float CarSpeed = 5.0f;
    private readonly Vector3 _startPosition = new(0.0f, 0.35f, 0.0f);
    private Vector3 _position;

    private SceneObject _car = null!;
    private SceneObject _carOrbit = null!;
    private SceneObject _orbiter = null!;

    public override string Name => "mașină cu orbită";

    public override IEnumerable<string> ActionNames => new[]
    {
        ActionLeft, ActionRight, ActionForward, ActionBack, ActionRestart
    };

    public override string Status => $"Poziție mașină: ({_position.X:F1}, {_position.Z:F1}) | Orbită sferă: {_carOrbit.Transform.Rotation.Y % 360:F0}° [W A S D / Săgeți]";

    public override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 4.5f, 6.5f);
        CameraTarget = new Vector3(0.0f, 0.5f, 0.0f);

        input.Bind(ActionLeft, Keys.A, Keys.Left);
        input.Bind(ActionRight, Keys.D, Keys.Right);
        input.Bind(ActionForward, Keys.W, Keys.Up);
        input.Bind(ActionBack, Keys.S, Keys.Down);
        input.Bind(ActionRestart, Keys.R);

        Mesh grid = AddMesh(Shapes.Grid(12, 1.0f, new Color4(0.28f, 0.32f, 0.38f, 1.0f)));
        Mesh cube = AddMesh(Shapes.ShadedCube());
        Mesh cylinder = AddMesh(Shapes.ShadedCylinder(0.5f, 1.0f, 20));
        Mesh sphere = AddMesh(Shapes.ShadedSphere(0.5f, 24, 16));

        // Podea
        AddObject("podea", grid);

        // Construcție mașină ierarhică
        BuildHierarchicalCar(cube, cylinder, sphere);

        ConsolePanel.PrintMessage("Scena 'Mașină cu orbită' încărcată! Folosește W A S D sau Săgețile pentru a conduce mașina.");
    }

    private void BuildHierarchicalCar(Mesh cube, Mesh cylinder, Mesh sphere)
    {
        _position = _startPosition;

        // 1. Corpul principal al mașinii (părintele rădăcină al vehiculului)
        _car = AddObject("mașină", cube);
        _car.Transform.Position = _position;
        _car.Transform.Scale = new Vector3(1.4f, 0.4f, 0.8f);
        _car.Tint = new Color4(0.92f, 0.22f, 0.22f, 1.0f); // Roșu aprins

        // 2. Cabina mașinii (copil al mașinii)
        SceneObject cabin = AddObject("cabină", cube, _car);
        cabin.Transform.Position = new Vector3(-0.05f, 0.65f, 0.0f);
        cabin.Transform.Scale = new Vector3(0.55f, 0.55f, 0.85f);
        cabin.Tint = new Color4(0.2f, 0.25f, 0.35f, 1.0f);

        // 3. Patru roți (copii ai mașinii)
        float[] wheelX = { -0.42f, 0.42f };
        float[] wheelZ = { -0.48f, 0.48f };
        foreach (float wx in wheelX)
        {
            foreach (float wz in wheelZ)
            {
                SceneObject wheel = AddObject("roată", cylinder, _car);
                wheel.Transform.Position = new Vector3(wx, -0.2f, wz);
                wheel.Transform.Scale = new Vector3(0.32f, 0.15f, 0.32f);
                wheel.Transform.Rotation = new Vector3(90.0f, 0.0f, 0.0f);
                wheel.Tint = new Color4(0.12f, 0.12f, 0.15f, 1.0f);
            }
        }

        // 4. Două faruri frontale (copii ai mașinii)
        SceneObject lightL = AddObject("far stânga", sphere, _car);
        lightL.Transform.Position = new Vector3(0.55f, 0.0f, -0.25f);
        lightL.Transform.Scale = new Vector3(0.18f);
        lightL.Tint = new Color4(1.0f, 1.0f, 0.3f, 1.0f);

        SceneObject lightR = AddObject("far dreapta", sphere, _car);
        lightR.Transform.Position = new Vector3(0.55f, 0.0f, 0.25f);
        lightR.Transform.Scale = new Vector3(0.18f);
        lightR.Tint = new Color4(1.0f, 1.0f, 0.3f, 1.0f);

        // 5. Pivotul orbitei (obiect fără mesh, copil al mașinii)
        // Se rotește continuu în jurul axei Y locale a mașinii
        _carOrbit = AddObject("pivot orbită", null, _car);
        _carOrbit.Transform.Position = new Vector3(0.0f, 0.3f, 0.0f);
        _carOrbit.Spin = new Vector3(0.0f, 140.0f, 0.0f); // 140 grade/secundă

        // 6. Sfera orbitală (copil al pivotului de orbită)
        // Distanțată la 1.6 unități de centru, urmărește rotația pivotului și mișcarea mașinii
        _orbiter = AddObject("sferă orbitală", sphere, _carOrbit);
        _orbiter.Transform.Position = new Vector3(1.6f, 0.0f, 0.0f);
        _orbiter.Transform.Scale = new Vector3(0.28f);
        _orbiter.Tint = new Color4(0.2f, 0.95f, 0.45f, 1.0f); // Verde neon
        _orbiter.Spin = new Vector3(0.0f, 240.0f, 0.0f);
    }

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input); // Actualizează rotația continuă (Spin) a pivotului și sferei

        if (input.WasPressed(ActionRestart))
        {
            _position = _startPosition;
            _car.Transform.Position = _position;
            ConsolePanel.PrintMessage("Poziția mașinii a fost resetată.");
        }

        // Deplasare mașină în planul XZ
        var move = new Vector2(
            input.Axis(ActionLeft, ActionRight),
            input.Axis(ActionForward, ActionBack)
        );

        if (move.LengthSquared > 1.0f)
        {
            move.Normalize();
        }

        if (move != Vector2.Zero)
        {
            _position.X = Math.Clamp(_position.X + move.X * CarSpeed * dt, -9.0f, 9.0f);
            _position.Z = Math.Clamp(_position.Z + move.Y * CarSpeed * dt, -9.0f, 9.0f);
            _car.Transform.Position = _position;
        }
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Poziție mașină  : ({_position.X:F2}, {_position.Y:F2}, {_position.Z:F2})";
        yield return $"Ierarhie        : Mașină -> Pivot orbită (Spin) -> Sferă orbitală";
        yield return $"Poziție sferă   : ({_orbiter.WorldPosition.X:F2}, {_orbiter.WorldPosition.Y:F2}, {_orbiter.WorldPosition.Z:F2})";
    }
}

