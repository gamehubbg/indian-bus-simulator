using UnityEngine;

namespace IndianBusSimulator
{
    public enum DriveMode
    {
        Career,
        FreeRoam,
        Highway,
        City,
        Parking,
        Transport
    }

    public enum Weather
    {
        Sunny,
        Cloudy,
        Rain,
        Fog
    }

    public sealed class IBSGame : MonoBehaviour
    {
        public static IBSGame Instance { get; private set; }

        public IBSWorld World { get; private set; }
        public IBSBus Bus { get; private set; }

        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Simulating => Playing && !Paused;

        public DriveMode Mode { get; private set; }
        public Weather CurrentWeather { get; private set; }

        public float Satisfaction { get; private set; } = 100f;
        public float Money { get; private set; } = 2500f;

        public bool Automatic = true;
        public float MasterVolume = 0.55f;

        Camera mainCamera;
        Camera mapCamera;
        RenderTexture mapTexture;

        Light sun;
        ParticleSystem rain;

        readonly string[] busNames =
        {
            "Deccan Luxury",
            "Konkan Sleeper",
            "Bharat City"
        };

        readonly string[] modeNames =
        {
            "Career",
            "Free Roam",
            "Highway Distance",
            "City Service",
            "Parking Challenge",
            "Passenger Transport"
        };

        int selectedBus;
        int selectedMode;
        int selectedWeather;
        int quality = 1;

        bool cockpit;
        bool carrying;
        bool completed;

        int targetStop;
        int passengers;

        float serviceRemaining;
        float messageRemaining;
        float distanceMetres;
        float timeOfDay = 9f;
        float previousZ;

        string message = "";
        Vector3 lastPosition;

        GUIStyle titleStyle;
        GUIStyle headingStyle;
        GUIStyle textStyle;
        GUIStyle smallStyle;
        GUIStyle speedStyle;
        GUIStyle buttonStyle;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindObjectOfType<IBSGame>() != null)
                return;

            new GameObject("Indian Bus Simulator")
                .AddComponent<IBSGame>();
        }

        void Awake()
        {
            Instance = this;

            Application.targetFrameRate = 60;
            Time.fixedDeltaTime = 0.02f;

            // Prevent the default template camera/light from duplicating ours.
            foreach (Camera c in FindObjectsOfType<Camera>())
                c.gameObject.SetActive(false);

            foreach (Light l in FindObjectsOfType<Light>())
                l.gameObject.SetActive(false);

            World = new GameObject("Procedural World")
                .AddComponent<IBSWorld>();

            World.Build(this);

            GameObject busObject = new GameObject("Player Bus");
            Bus = busObject.AddComponent<IBSBus>();
            Bus.Build(this, selectedBus);

            mainCamera = new GameObject("Driving Camera")
                .AddComponent<Camera>();

            mainCamera.tag = "MainCamera";
            mainCamera.nearClipPlane = 0.08f;
            mainCamera.farClipPlane = 950f;
            mainCamera.fieldOfView = 65f;
            mainCamera.gameObject.AddComponent<AudioListener>();

            mapTexture = new RenderTexture(256, 256, 16);
            mapTexture.name = "Runtime Minimap";
            mapTexture.Create();

            mapCamera = new GameObject("Minimap Camera")
                .AddComponent<Camera>();

            mapCamera.orthographic = true;
            mapCamera.orthographicSize = 205f;
            mapCamera.nearClipPlane = 1f;
            mapCamera.farClipPlane = 500f;
            mapCamera.targetTexture = mapTexture;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(0.13f, 0.20f, 0.14f);
            mapCamera.transform.SetPositionAndRotation(
                new Vector3(0f, 300f, 0f),
                Quaternion.Euler(90f, 0f, 0f));

            sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;

            BuildRain();
            ApplyQuality();
            ResetSession();
            UpdateLighting();

            Time.timeScale = 0f;
        }

        void BuildRain()
        {
            GameObject root = new GameObject("Rain");
            rain = root.AddComponent<ParticleSystem>();

            var main = rain.main;
            main.loop = true;
            main.startLifetime = 1.3f;
            main.startSpeed = 24f;
            main.startSize = 0.045f;
            main.maxParticles = 3500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.65f, 0.78f, 0.9f, 0.6f);

            var emission = rain.emission;
            emission.rateOverTime = 1100f;

            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(55f, 1f, 55f);

            root.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 4f;

            Shader shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            if (shader != null)
                renderer.material = new Material(shader);

            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void ResetSession()
        {
            Bus.ResetVehicle(
                new Vector3(86f, 0.35f, -135f),
                Quaternion.identity);

            Satisfaction = 100f;
            Money = 2500f;
            passengers = 0;
            carrying = false;
            completed = false;
            serviceRemaining = 0f;
            distanceMetres = 0f;
            targetStop = 0;
            previousZ = Bus.transform.position.z;
            lastPosition = Bus.transform.position;

            World.ResetPassengers();
        }

        void StartGame()
        {
            Mode = (DriveMode)selectedMode;
            CurrentWeather = (Weather)selectedWeather;

            Bus.Configure(selectedBus);
            ResetSession();

            Playing = true;
            Paused = false;
            Time.timeScale = 1f;

            Notify("Drive on the left. Follow the controls below.", 6f);
        }

        void Update()
        {
            AudioListener.volume = MasterVolume;

            if (Input.GetKeyDown(KeyCode.Escape) && Playing)
            {
                Paused = !Paused;
                Time.timeScale = Paused ? 0f : 1f;
            }

            if (!Simulating)
                return;

            float dt = Time.deltaTime;

            if (Input.GetKeyDown(KeyCode.C))
                cockpit = !cockpit;

            if (Input.GetKeyDown(KeyCode.Backspace))
            {
                Bus.ResetVehicle(
                    new Vector3(86f, 0.35f, -135f),
                    Quaternion.identity);

                previousZ = Bus.transform.position.z;
                lastPosition = Bus.transform.position;
                Fine(100f, "Recovery assistance");
            }

            timeOfDay = Mathf.Repeat(timeOfDay + dt / 90f, 24f);
            messageRemaining = Mathf.Max(0f, messageRemaining - dt);

            Vector3 position = Bus.transform.position;
            distanceMetres += Vector3.Distance(position, lastPosition);
            lastPosition = position;

            CheckTrafficSignal(position);
            UpdateMission(dt);
            UpdateLighting();

            if (Bus.SpeedKph > World.SpeedLimitAt(position))
            {
                Satisfaction = Mathf.Max(
                    0f, Satisfaction - dt * 0.22f);
            }

            if (Bus.DoorOpen && Bus.SpeedKph > 3f)
            {
                Satisfaction = Mathf.Max(
                    0f, Satisfaction - dt * 1.5f);
            }
        }

        void CheckTrafficSignal(Vector3 position)
        {
            bool crossed = (previousZ < 0f && position.z >= 0f)
                || (previousZ > 0f && position.z <= 0f);

            if (crossed
                && Mathf.Abs(Mathf.Abs(position.x) - 86f) < 8f
                && !World.NorthSouthGreen
                && Bus.SpeedKph > 3f)
            {
                Fine(500f, "Red-light violation");
            }

            previousZ = position.z;
        }

        void UpdateMission(float dt)
        {
            if (completed)
                return;

            if (Mode == DriveMode.FreeRoam)
                return;

            if (Mode == DriveMode.Highway)
            {
                if (distanceMetres >= 1500f)
                {
                    Money += 1200f;
                    completed = true;
                    Notify("Distance contract complete: +Rs 1200", 8f);
                }

                return;
            }

            if (Mode == DriveMode.Parking)
            {
                float distance = Vector3.Distance(
                    Bus.transform.position, World.ParkingPosition);

                bool aligned = Vector3.Dot(
                    Bus.transform.forward, Vector3.forward) > 0.97f;

                if (distance < 3f && Bus.SpeedKph < 1f && aligned)
                {
                    Money += 700f;
                    completed = true;
                    Notify("Parking complete: +Rs 700", 8f);
                }

                return;
            }

            if (serviceRemaining > 0f)
            {
                // Service requires the player to remain safely stopped.
                if (Bus.SpeedKph > 1f || !Bus.DoorOpen)
                {
                    serviceRemaining = 0f;
                    Notify("Service cancelled: stop and reopen the door.");
                    return;
                }

                serviceRemaining -= dt;

                if (serviceRemaining <= 0f)
                    FinishService();

                return;
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                float distance = Vector3.Distance(
                    Bus.transform.position,
                    World.Stops[targetStop].LanePosition);

                if (distance > 13f)
                {
                    Notify("Stop closer to the marked bus stop.");
                    return;
                }

                if (Bus.SpeedKph > 1f || !Bus.DoorOpen)
                {
                    Notify("Stop fully and open the passenger door with O.");
                    return;
                }

                serviceRemaining = 4f;
                World.AnimateTransfer(targetStop, !carrying);

                Notify(carrying
                    ? "Passengers are leaving..."
                    : "Passengers are boarding...");
            }
        }

        void FinishService()
        {
            if (!carrying)
            {
                passengers = Mode == DriveMode.Transport ? 12 : 8;
                carrying = true;

                int step = Mode == DriveMode.Transport ? 3 : 1;
                targetStop = (targetStop + step) % World.Stops.Length;

                Notify("Boarding complete. Close the door and depart.");
            }
            else
            {
                float fare = passengers * 35f
                    * Mathf.Lerp(0.5f, 1.2f, Satisfaction / 100f);

                Money += Mathf.Round(fare);
                passengers = 0;
                carrying = false;

                if (Mode == DriveMode.Transport)
                {
                    completed = true;
                    Notify("Transport contract complete.", 7f);
                }
                else
                {
                    targetStop = (targetStop + 1) % World.Stops.Length;
                    Satisfaction = Mathf.Min(100f, Satisfaction + 4f);
                    Notify("Passengers delivered. Fare collected.");
                }
            }
        }

        void LateUpdate()
        {
            if (Bus == null || mainCamera == null)
                return;

            if (cockpit)
            {
                mainCamera.transform.SetPositionAndRotation(
                    Bus.transform.TransformPoint(
                        new Vector3(0.65f, 2.38f, 2.65f)),
                    Bus.transform.rotation);
            }
            else
            {
                Vector3 target = Bus.transform.TransformPoint(
                    new Vector3(0f, 5.2f, -12.8f));

                float blend = 1f - Mathf.Exp(
                    -6f * Time.unscaledDeltaTime);

                mainCamera.transform.position = Vector3.Lerp(
                    mainCamera.transform.position, target, blend);

                mainCamera.transform.LookAt(
                    Bus.transform.position + Vector3.up * 1.8f);
            }

            if (rain != null)
            {
                rain.transform.position =
                    Bus.transform.position + Vector3.up * 18f;
            }
        }

        void UpdateLighting()
        {
            float daylight = Mathf.Clamp01(
                Mathf.Sin((timeOfDay - 6f) / 12f * Mathf.PI));

            float weatherLight = CurrentWeather == Weather.Sunny
                ? 1f : 0.62f;

            sun.transform.rotation = Quaternion.Euler(
                (timeOfDay - 6f) * 15f, -35f, 0f);

            sun.intensity = Mathf.Lerp(0.03f, 1.2f, daylight)
                * weatherLight;

            sun.color = Color.Lerp(
                new Color(0.50f, 0.62f, 0.95f),
                new Color(1f, 0.95f, 0.82f),
                daylight);

            RenderSettings.ambientMode =
                UnityEngine.Rendering.AmbientMode.Flat;

            RenderSettings.ambientLight = Color.Lerp(
                new Color(0.06f, 0.08f, 0.13f),
                new Color(0.52f, 0.57f, 0.63f),
                daylight * weatherLight);

            Color sky = Color.Lerp(
                new Color(0.015f, 0.025f, 0.07f),
                new Color(0.43f, 0.68f, 0.86f),
                daylight);

            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = sky;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = sky;

            RenderSettings.fogDensity =
                CurrentWeather == Weather.Fog ? 0.012f :
                CurrentWeather == Weather.Rain ? 0.0045f : 0.0014f;

            bool shouldRain = CurrentWeather == Weather.Rain;

            if (shouldRain && !rain.isPlaying)
                rain.Play();

            if (!shouldRain && rain.isPlaying)
            {
                rain.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            World.SetNight(daylight < 0.2f);
        }

        public void CollisionPenalty(float impact)
        {
            if (!Simulating || impact < 2.5f)
                return;

            Satisfaction = Mathf.Max(
                0f, Satisfaction - Mathf.Clamp(impact, 2f, 15f));

            Fine(Mathf.Round(impact * 30f), "Collision");
        }

        public void Fine(float amount, string reason)
        {
            Money = Mathf.Max(0f, Money - amount);
            Notify(reason + ": -Rs " + amount.ToString("0"));
        }

        public void Notify(string text, float duration = 4f)
        {
            message = text;
            messageRemaining = duration;
        }

        void ApplyQuality()
        {
            QualitySettings.vSyncCount = 0;
            QualitySettings.antiAliasing =
                quality == 0 ? 0 : quality == 1 ? 2 : 4;

            QualitySettings.shadows = quality == 0
                ? ShadowQuality.Disable
                : ShadowQuality.All;

            QualitySettings.shadowDistance = quality == 2 ? 150f : 75f;

            if (mainCamera != null)
                mainCamera.farClipPlane = quality == 0 ? 550f : 950f;
        }

        void PrepareStyles()
        {
            if (titleStyle != null)
                return;

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 36,
                fontStyle = FontStyle.Bold
            };

            titleStyle.normal.textColor = Color.white;

            headingStyle = new GUIStyle(titleStyle) { fontSize = 22 };

            textStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                wordWrap = true
            };

            textStyle.normal.textColor = Color.white;

            smallStyle = new GUIStyle(textStyle) { fontSize = 14 };

            speedStyle = new GUIStyle(titleStyle) { fontSize = 48 };

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 17
            };
        }

        void Panel(Rect rect)
        {
            Color old = GUI.color;
            GUI.color = new Color(0.035f, 0.08f, 0.10f, 0.93f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void OnGUI()
        {
            if (Bus == null)
                return;

            PrepareStyles();

            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(
                Vector3.zero,
                Quaternion.identity,
                new Vector3(
                    Screen.width / 1280f,
                    Screen.height / 720f,
                    1f));

            if (!Playing || Paused)
                DrawMenu();
            else
                DrawHUD();

            GUI.matrix = oldMatrix;
        }

        void DrawMenu()
        {
            Panel(new Rect(30, 25, 610, 670));

            GUI.Label(
                new Rect(55, 45, 560, 55),
                "INDIAN BUS SIMULATOR",
                titleStyle);

            GUI.Label(
                new Rect(58, 103, 540, 30),
                "Procedural driving prototype • Unity",
                smallStyle);

            GUI.Label(new Rect(58, 148, 500, 30),
                "GARAGE — " + busNames[selectedBus], headingStyle);

            if (GUI.Button(new Rect(58, 188, 165, 38),
                "Previous bus", buttonStyle))
            {
                selectedBus = (selectedBus + 2) % 3;
                Bus.Configure(selectedBus);
            }

            if (GUI.Button(new Rect(235, 188, 165, 38),
                "Next bus", buttonStyle))
            {
                selectedBus = (selectedBus + 1) % 3;
                Bus.Configure(selectedBus);
            }

            GUI.Label(new Rect(58, 245, 500, 28),
                "MODE: " + modeNames[selectedMode], textStyle);

            if (GUI.Button(new Rect(58, 280, 245, 36),
                "Change mode", buttonStyle))
                selectedMode = (selectedMode + 1) % modeNames.Length;

            GUI.Label(new Rect(58, 328, 500, 28),
                "WEATHER: " + ((Weather)selectedWeather), textStyle);

            if (GUI.Button(new Rect(58, 363, 245, 36),
                "Change weather", buttonStyle))
                selectedWeather = (selectedWeather + 1) % 4;

            Automatic = GUI.Toggle(
                new Rect(58, 420, 400, 28),
                Automatic,
                " Automatic transmission");

            GUI.Label(new Rect(58, 456, 150, 25),
                "Master volume", smallStyle);

            MasterVolume = GUI.HorizontalSlider(
                new Rect(220, 465, 250, 20),
                MasterVolume, 0f, 1f);

            if (GUI.Button(new Rect(58, 495, 245, 36),
                "Graphics: " + new[] { "Low", "Medium", "High" }[quality],
                buttonStyle))
            {
                quality = (quality + 1) % 3;
                ApplyQuality();
            }

            if (GUI.Button(new Rect(58, 555, 245, 48),
                Paused ? "Resume" : "Play", buttonStyle))
            {
                if (Paused)
                {
                    Paused = false;
                    Time.timeScale = 1f;
                }
                else
                    StartGame();
            }

            if (Paused &&
                GUI.Button(new Rect(322, 555, 245, 48),
                    "New session", buttonStyle))
            {
                StartGame();
            }

            GUI.Label(new Rect(58, 625, 520, 45),
                "Fictional vehicles • No third-party art or music",
                smallStyle);
        }

        string Objective()
        {
            if (completed)
                return "Objective complete. Continue driving or start a new session.";

            if (Mode == DriveMode.FreeRoam)
                return "Explore freely. Traffic rules still apply.";

            if (Mode == DriveMode.Highway)
                return "Distance contract: "
                    + (distanceMetres / 1000f).ToString("0.00")
                    + " / 1.50 km";

            if (Mode == DriveMode.Parking)
                return "Park in the green bay near the south-east depot, facing north.";

            return (carrying ? "DROP OFF: " : "PICK UP: ")
                + World.Stops[targetStop].Name
                + " • "
                + Vector3.Distance(
                    Bus.transform.position,
                    World.Stops[targetStop].LanePosition).ToString("0")
                + " m"
                + (serviceRemaining > 0f
                    ? " • servicing " + serviceRemaining.ToString("0.0") + "s"
                    : "");
        }

        void DrawHUD()
        {
            Panel(new Rect(22, 20, 800, 95));
            GUI.Label(new Rect(40, 32, 760, 35),
                Objective(), headingStyle);

            GUI.Label(new Rect(40, 76, 760, 28),
                "Rs " + Money.ToString("0")
                + "     Passengers " + passengers
                + "     Satisfaction " + Satisfaction.ToString("0") + "%"
                + "     " + ((int)timeOfDay).ToString("00") + ":"
                + ((int)((timeOfDay % 1f) * 60f)).ToString("00"),
                smallStyle);

            Panel(new Rect(22, 525, 285, 172));

            GUI.Label(new Rect(42, 535, 200, 65),
                Bus.SpeedKph.ToString("000"), speedStyle);

            GUI.Label(new Rect(205, 568, 75, 30), "km/h", textStyle);

            GUI.Label(new Rect(43, 607, 245, 28),
                "Gear " + Bus.GearLabel
                + "    Fuel " + Bus.Fuel.ToString("0") + "%",
                textStyle);

            GUI.Label(new Rect(43, 643, 245, 36),
                (Automatic ? "AUTO" : "MANUAL")
                + "  |  Door " + (Bus.DoorOpen ? "OPEN" : "CLOSED"),
                smallStyle);

            Panel(new Rect(995, 20, 265, 290));
            GUI.DrawTexture(new Rect(1005, 30, 245, 245), mapTexture);
            GUI.Label(new Rect(1013, 277, 238, 24),
                "North ↑   Bus: bright roof marker", smallStyle);

            Panel(new Rect(330, 595, 650, 102));
            GUI.Label(new Rect(345, 607, 625, 82),
                "W accelerate • S brake • Space handbrake • R reverse\n"
                + "A/D steer • C camera • O door • F passenger service\n"
                + "Q/E gears + Left Shift clutch • L lights • Z/X indicators\n"
                + "H horn • Backspace recover • Esc pause/settings",
                smallStyle);

            if (messageRemaining > 0f)
            {
                Panel(new Rect(315, 135, 650, 58));
                GUI.Label(new Rect(332, 146, 620, 40),
                    message, textStyle);
            }
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;

            if (mapTexture != null)
            {
                mapTexture.Release();
                Destroy(mapTexture);
            }

            if (Instance == this)
                Instance = null;
        }
    }
}
