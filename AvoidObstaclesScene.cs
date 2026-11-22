using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// TEMA - Varianta B: Evită obstacolele (Endless Runner cu forme simple).
/// 
/// Un joc minimalist și dinamic pe un drum cu 3 benzi:
///  - Jucătorul stă pe loc (pe axa Z = 2.0) și este reprezentat printr-un cub simplu și umbră.
///  - A / D sau Săgeți (apăsare): mută jucătorul lin pe banda vecină (Tween cu EaseOut, 0.15s &lt; 0.2s).
///  - Space: salt cu gravitație (fizică semi-implicită Euler).
///  - Obstacolele sunt forme simple (cuburi):
///      * Joase (portocalii): se pot sări.
///      * Înalte (roșii): trebuie ocolite prin schimbarea benzii.
///  - Viteza lumii și frecvența obstacolelor cresc în timp.
///  - Detecția coliziunilor se face prin AABB (cutii aliniate cu axele).
///  - La coliziune jocul se oprește, titlul și consola arată scorul și recordul, iar R pornește un joc nou.
///  - Marcajele de pe drum se deplasează odată cu lumea pentru senzația de viteză.
/// </summary>
public sealed class AvoidObstaclesScene : Scene
{
    // Acțiuni de input cu nume
    public const string ActionLeft = "stânga";
    public const string ActionRight = "dreapta";
    public const string ActionJump = "salt";
    public const string ActionRestart = "repornește jocul";

    // Benzi de circulație pe axa X
    public static readonly float[] LanePositions = { -2.2f, 0.0f, 2.2f };
    private const float PlayerZ = 2.0f;
    private const float GroundY = 0.4f;

    // Fizica saltului (Euler semi-implicit)
    private const float JumpSpeed = 9.5f;
    private const float Gravity = 28.0f;

    // Viteza și dificultatea jocului
    private const float InitialSpeed = 12.0f;
    private const float MaxSpeed = 32.0f;
    private const float SpawnZ = -45.0f;
    private const float DespawnZ = 8.0f;

    // Jucătorul (cub simplu + umbră pe drum)
    private SceneObject _playerBody = null!;
    private SceneObject _playerShadow = null!;
    private Tween _laneTween = null!;
    private int _currentLane = 1;       // 0 = stânga, 1 = centru, 2 = dreapta
    private float _playerY = GroundY;
    private float _verticalSpeed = 0.0f;

    // Starea jocului
    private bool _gameOver;
    private float _timeSurvived;
    private float _highScore;
    private float _speed = InitialSpeed;
    private float _spawnTimer = 1.0f;
    private readonly Random _rng = new();

    // Marcaje pe drum pentru senzația de viteză
    private readonly List<SceneObject> _roadMarkings = new();
    private const float MarkingStartDistance = -50.0f;
    private const float MarkingEndDistance = 15.0f;

    // Bounding Box struct pentru coliziuni AABB
    public readonly struct AABB
    {
        public readonly Vector3 Min;
        public readonly Vector3 Max;

        public AABB(Vector3 center, Vector3 size)
        {
            Vector3 half = size * 0.5f;
            Min = center - half;
            Max = center + half;
        }

        public bool Intersects(AABB other)
        {
            return Min.X <= other.Max.X && Max.X >= other.Min.X &&
                   Min.Y <= other.Max.Y && Max.Y >= other.Min.Y &&
                   Min.Z <= other.Max.Z && Max.Z >= other.Min.Z;
        }
    }

    // Gestionarea obstacolelor active
    private sealed class ActiveObstacle
    {
        public SceneObject Root = null!;
        public bool IsHigh;
        public Vector3 Size;
        public bool Active;

        public AABB GetAABB() => new(Root.Transform.Position, Size);
    }

    private readonly List<ActiveObstacle> _obstaclePool = new();

    public override string Name => "Varianta B: Evită obstacolele";

    public override IEnumerable<string> ActionNames => new[]
    {
        ActionLeft, ActionRight, ActionJump, ActionRestart
    };

    public override string Status => _gameOver
        ? $"SFÂRȘIT DE JOC! Scor: {_timeSurvived:F1}s | Record: {_highScore:F1}s [R: Restart]"
        : $"Scor: {_timeSurvived:F1}s | Record: {_highScore:F1}s | Viteză: {_speed:F1} m/s | Banda: {LaneName(_currentLane)}";

    private static string LaneName(int lane) => lane switch
    {
        0 => "Stânga",
        1 => "Centru",
        2 => "Dreapta",
        _ => "Necunoscut"
    };

    public override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 4.0f, 7.5f);
        CameraTarget = new Vector3(0.0f, 1.0f, -12.0f);

        input.Bind(ActionLeft, Keys.A, Keys.Left);
        input.Bind(ActionRight, Keys.D, Keys.Right);
        input.Bind(ActionJump, Keys.Space);
        input.Bind(ActionRestart, Keys.R);

        Mesh cube = AddMesh(Shapes.ShadedCube());
        Mesh disk = AddMesh(Shapes.ShadedCylinder(0.5f, 0.02f, 24));

        BuildRoadAndMarkings(cube);
        BuildPlayer(cube, disk);
        BuildObstacles(cube);

        ConsolePanel.PrintMessage("Scena Varianta B încărcată! A / D sau Săgeți pentru benzi, Space pentru salt, R pentru restart.");
    }

    // --- Drumul și marcajele rutiere (forme simple) -------------------------------------------

    private void BuildRoadAndMarkings(Mesh cube)
    {
        // 1. Suprafața drumului (un cub plat mare)
        SceneObject road = AddObject("drum", cube);
        road.Transform.Position = new Vector3(0.0f, -0.05f, -17.5f);
        road.Transform.Scale = new Vector3(7.2f, 0.1f, 65.0f);
        road.Tint = new Color4(0.18f, 0.20f, 0.24f, 1.0f); // Asfalt închis

        // 2. Borduri laterale simple
        SceneObject curbL = AddObject("bordură stânga", cube);
        curbL.Transform.Position = new Vector3(-3.7f, 0.05f, -17.5f);
        curbL.Transform.Scale = new Vector3(0.2f, 0.15f, 65.0f);
        curbL.Tint = new Color4(0.85f, 0.35f, 0.25f, 1.0f);

        SceneObject curbR = AddObject("bordură dreapta", cube);
        curbR.Transform.Position = new Vector3(3.7f, 0.05f, -17.5f);
        curbR.Transform.Scale = new Vector3(0.2f, 0.15f, 65.0f);
        curbR.Tint = new Color4(0.85f, 0.35f, 0.25f, 1.0f);

        // 3. Marcajele punctate dintre cele 3 benzi (X = -1.1 și X = +1.1)
        float[] dividers = { -1.1f, 1.1f };
        for (float z = MarkingStartDistance; z <= MarkingEndDistance; z += 4.0f)
        {
            foreach (float x in dividers)
            {
                SceneObject mark = AddObject("marcaj", cube);
                mark.Transform.Position = new Vector3(x, 0.015f, z);
                mark.Transform.Scale = new Vector3(0.12f, 0.02f, 2.0f);
                mark.Tint = new Color4(0.95f, 0.95f, 0.95f, 1.0f);
                _roadMarkings.Add(mark);
            }
        }
    }

    // --- Jucătorul (cub simplu + umbră pe podea) ----------------------------------------------

    private void BuildPlayer(Mesh cube, Mesh disk)
    {
        // Jucătorul este un cub simplu, curat, fără accesorii complicate
        _playerBody = AddObject("jucător", cube);
        _playerBody.Transform.Position = new Vector3(LanePositions[_currentLane], GroundY, PlayerZ);
        _playerBody.Transform.Scale = new Vector3(0.8f, 0.8f, 0.8f);
        _playerBody.Tint = new Color4(0.15f, 0.80f, 0.95f, 1.0f); // Cyan aprins

        // Umbra pe șosea
        _playerShadow = AddObject("umbră jucător", disk);
        _playerShadow.Tint = new Color4(0.06f, 0.06f, 0.09f, 1.0f);
        _playerShadow.Transform.Position = new Vector3(LanePositions[_currentLane], 0.01f, PlayerZ);
        _playerShadow.Transform.Scale = new Vector3(0.9f, 1.0f, 0.9f);

        // Tween cu EaseOut pentru schimbarea lină a benzii (durată sub 0.2 s, conform cerinței)
        _laneTween = new Tween(
            new Vector3(LanePositions[_currentLane], GroundY, PlayerZ),
            new Vector3(LanePositions[_currentLane], GroundY, PlayerZ),
            0.15f,
            Easing.EaseOut
        );
    }

    // --- Obstacole simple (cuburi joase și cuburi înalte) -------------------------------------

    private void BuildObstacles(Mesh cube)
    {
        // 10 obstacole joase (cuburi portocalii de înălțime 0.5 - pot fi sărite)
        for (int i = 0; i < 10; i++)
        {
            SceneObject low = AddObject($"obstacol jos {i}", cube);
            low.Transform.Scale = new Vector3(1.8f, 0.5f, 0.6f);
            low.Tint = new Color4(1.0f, 0.65f, 0.15f, 1.0f); // Portocaliu
            low.Visible = false;

            _obstaclePool.Add(new ActiveObstacle
            {
                Root = low,
                IsHigh = false,
                Size = new Vector3(1.8f, 0.5f, 0.6f),
                Active = false
            });
        }

        // 10 obstacole înalte (cuburi roșii de înălțime 2.6 - trebuie ocolite)
        for (int i = 0; i < 10; i++)
        {
            SceneObject high = AddObject($"obstacol înalt {i}", cube);
            high.Transform.Scale = new Vector3(1.8f, 2.6f, 0.6f);
            high.Tint = new Color4(0.92f, 0.18f, 0.25f, 1.0f); // Roșu
            high.Visible = false;

            _obstaclePool.Add(new ActiveObstacle
            {
                Root = high,
                IsHigh = true,
                Size = new Vector3(1.8f, 2.6f, 0.6f),
                Active = false
            });
        }
    }

    // --- Actualizarea logicii jocului ---------------------------------------------------------

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);

        // R pornește un joc nou
        if (input.WasPressed(ActionRestart))
        {
            RestartGame();
            return;
        }

        // Dacă jocul s-a oprit la coliziune, nu mai actualizăm deplasarea
        if (_gameOver)
        {
            return;
        }

        // 1. Progresia timpului și creșterea vitezei lumii
        _timeSurvived += dt;
        _speed = MathF.Min(InitialSpeed + _timeSurvived * 0.5f, MaxSpeed);

        // 2. Schimbarea lină a benzii (Tween cu EaseOut sub 0.2 s)
        if (input.WasPressed(ActionLeft) && _currentLane > 0)
        {
            _currentLane--;
            Vector3 target = new(LanePositions[_currentLane], GroundY, PlayerZ);
            _laneTween.GoTo(target, 0.15f);
        }
        else if (input.WasPressed(ActionRight) && _currentLane < LanePositions.Length - 1)
        {
            _currentLane++;
            Vector3 target = new(LanePositions[_currentLane], GroundY, PlayerZ);
            _laneTween.GoTo(target, 0.15f);
        }
        _laneTween.Update(dt);

        // 3. Saltul cu gravitație (secțiunea 5.4 - Euler semi-implicit)
        bool onGround = _playerY <= GroundY + 1e-4f;
        if (onGround && input.WasPressed(ActionJump))
        {
            _verticalSpeed = JumpSpeed;
        }

        if (!onGround || _verticalSpeed > 0.0f)
        {
            _verticalSpeed -= Gravity * dt;
            _playerY += _verticalSpeed * dt;
            if (_playerY <= GroundY)
            {
                _playerY = GroundY;
                _verticalSpeed = 0.0f;
            }
        }

        // Actualizare poziție jucător și umbră
        float currentX = _laneTween.Value.X;
        _playerBody.Transform.Position = new Vector3(currentX, _playerY, PlayerZ);

        float height = _playerY - GroundY;
        float shadowScale = 1.0f / (1.0f + 0.45f * height);
        _playerShadow.Transform.Position = new Vector3(currentX, 0.01f, PlayerZ);
        _playerShadow.Transform.Scale = new Vector3(0.9f * shadowScale, 1.0f, 0.9f * shadowScale);

        // 4. Deplasarea marcajelor pe drum odată cu lumea (senzația de viteză)
        UpdateRoadMarkings(dt);

        // 5. Deplasarea și generarea obstacolelor
        UpdateObstacles(dt);

        // 6. Testarea coliziunilor AABB
        CheckCollisions();
    }

    private void UpdateRoadMarkings(float dt)
    {
        float advance = _speed * dt;
        float span = MarkingEndDistance - MarkingStartDistance;

        foreach (SceneObject mark in _roadMarkings)
        {
            Vector3 p = mark.Transform.Position;
            p.Z += advance;
            if (p.Z > MarkingEndDistance)
            {
                p.Z -= span;
            }
            mark.Transform.Position = p;
        }
    }

    private void UpdateObstacles(float dt)
    {
        // Deplasarea obstacolelor active spre jucător (+Z)
        foreach (ActiveObstacle obs in _obstaclePool)
        {
            if (!obs.Active) continue;

            Vector3 p = obs.Root.Transform.Position;
            p.Z += _speed * dt;
            obs.Root.Transform.Position = p;

            // Eliberare când trec în spatele camerei
            if (p.Z > DespawnZ)
            {
                obs.Active = false;
                obs.Root.Visible = false;
            }
        }

        // Frecvența obstacolelor crește în timp
        float spawnInterval = MathF.Max(0.7f, 1.8f - _timeSurvived * 0.025f);
        _spawnTimer -= dt;
        if (_spawnTimer <= 0.0f)
        {
            _spawnTimer = spawnInterval;
            SpawnWave();
        }
    }

    private void SpawnWave()
    {
        // Generare cu una sau două benzi ocupate (lăsând mereu cel puțin o cale liberă sau săribilă)
        int pattern = _rng.Next(100);
        if (pattern < 65)
        {
            // Un singur obstacol
            int lane = _rng.Next(3);
            bool isHigh = _rng.Next(2) == 0;
            SpawnObstacle(lane, isHigh, SpawnZ);
        }
        else
        {
            // Două obstacole pe benzi diferite
            int openLane = _rng.Next(3);
            for (int lane = 0; lane < 3; lane++)
            {
                if (lane == openLane) continue;
                bool isHigh = _rng.Next(2) == 0;
                SpawnObstacle(lane, isHigh, SpawnZ);
            }
        }
    }

    private void SpawnObstacle(int lane, bool isHigh, float z)
    {
        ActiveObstacle? obs = _obstaclePool.FirstOrDefault(o => !o.Active && o.IsHigh == isHigh);
        if (obs == null) return;

        // Obstacolele joase stau pe sol (Y = 0.25), cele înalte stau pe sol (Y = 1.3)
        float y = isHigh ? 1.3f : 0.25f;
        obs.Root.Transform.Position = new Vector3(LanePositions[lane], y, z);
        obs.Active = true;
        obs.Root.Visible = true;
    }

    private void CheckCollisions()
    {
        // Cutia AABB a jucătorului
        Vector3 playerSize = new(0.75f, 0.75f, 0.75f);
        AABB playerBox = new(_playerBody.Transform.Position, playerSize);

        foreach (ActiveObstacle obs in _obstaclePool)
        {
            if (!obs.Active) continue;

            if (playerBox.Intersects(obs.GetAABB()))
            {
                // Coliziune detectată! Oprim jocul
                _gameOver = true;
                if (_timeSurvived > _highScore)
                {
                    _highScore = _timeSurvived;
                }
                ConsolePanel.PrintMessage($"COLIZIUNE! Scor: {_timeSurvived:F1}s | Record: {_highScore:F1}s | Apasă R pentru a reîncepe.");
                break;
            }
        }
    }

    private void RestartGame()
    {
        _gameOver = false;
        _timeSurvived = 0.0f;
        _speed = InitialSpeed;
        _spawnTimer = 1.0f;
        _currentLane = 1;
        _playerY = GroundY;
        _verticalSpeed = 0.0f;

        Vector3 startPos = new(LanePositions[_currentLane], GroundY, PlayerZ);
        _playerBody.Transform.Position = startPos;
        _playerShadow.Transform.Position = new Vector3(startPos.X, 0.01f, startPos.Z);
        _laneTween.GoTo(startPos, 0.001f);

        foreach (ActiveObstacle obs in _obstaclePool)
        {
            obs.Active = false;
            obs.Root.Visible = false;
        }

        ConsolePanel.PrintMessage("Joc nou pornit! Evită obstacolele!");
    }

    public override IEnumerable<string> Describe()
    {
        foreach (string line in base.Describe()) yield return line;
        yield return $"Stare joc        : {(_gameOver ? "SFÂRȘIT DE JOC (apasă R)" : "În desfășurare")}";
        yield return $"Timp supraviețuit: {_timeSurvived:F2} s   Record: {_highScore:F2} s";
        yield return $"Viteza lumii     : {_speed:F1} m/s";
        yield return $"Banda jucător    : {LaneName(_currentLane)} (X = {_laneTween.Value.X:F2})   Înălțime: {_playerY:F2} ({(_playerY <= GroundY + 1e-4f ? "pe sol" : "în aer")})";
        yield return $"Obstacole active : {_obstaclePool.Count(o => o.Active)}";
    }
}
