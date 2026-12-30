using System.Collections.Generic;
using UnityEngine;

namespace IndianBusSimulator
{
    public sealed class IBSWorld : MonoBehaviour
    {
        public sealed class Stop
        {
            public string Name;
            public Vector3 LanePosition;
            public Vector3 PavementPosition;
            public Vector3 Forward;
        }

        sealed class TrafficVehicle
        {
            public Rigidbody Body;
            public float Distance;
            public float Speed;
            public float Length;
        }

        sealed class Pedestrian
        {
            public Transform Root;
            public Transform LeftLeg;
            public Transform RightLeg;
            public Vector3 Home;
            public Vector3 Target;
            public int StopIndex;
            public bool Moving;
            public bool HideOnArrival;
        }

        public Stop[] Stops { get; private set; }
        public Vector3 ParkingPosition => new Vector3(64f, 0f, -121f);

        public bool NorthSouthGreen => Mathf.Repeat(Time.time, 32f) < 18f;

        IBSGame game;
        Transform worldRoot;

        readonly List<TrafficVehicle> traffic = new List<TrafficVehicle>();
        readonly List<Pedestrian> pedestrians = new List<Pedestrian>();
        readonly List<Renderer> streetLamps = new List<Renderer>();
        readonly List<Renderer> signalLamps = new List<Renderer>();

        readonly Dictionary<string, Material> materialCache =
            new Dictionary<string, Material>();

        Material asphalt;
        Material concrete;
        Material grass;
        Material white;
        Material dark;
        Material lampOff;
        Material lampOn;
        Material signalRed;
        Material signalGreen;

        bool lastNight;
        bool nightInitialized;

        const float LoopLength = 968f;

        public void Build(IBSGame owner)
        {
            game = owner;
            worldRoot = transform;

            Random.InitState(2048);

            asphalt = Material(new Color(0.13f, 0.14f, 0.15f), 0.12f);
            concrete = Material(new Color(0.54f, 0.53f, 0.48f));
            grass = Material(new Color(0.29f, 0.39f, 0.17f));
            white = Material(new Color(0.85f, 0.83f, 0.69f));
            dark = Material(new Color(0.06f, 0.07f, 0.08f));

            lampOff = Material(new Color(0.33f, 0.31f, 0.19f));
            lampOn = Material(new Color(1f, 0.83f, 0.42f), 0.3f, true);
            signalRed = Material(Color.red, 0.2f, true);
            signalGreen = Material(Color.green, 0.2f, true);

            Part("Ground", worldRoot,
                new Vector3(0, -0.35f, 0),
                new Vector3(1500, 0.4f, 1500), grass, true);

            Road(new Vector3(90, -0.1f, 0), new Vector3(18, 0.2f, 338));
            Road(new Vector3(-90, -0.1f, 0), new Vector3(18, 0.2f, 338));
            Road(new Vector3(0, -0.1f, 160), new Vector3(198, 0.2f, 18));
            Road(new Vector3(0, -0.1f, -160), new Vector3(198, 0.2f, 18));

            Road(new Vector3(0, -0.1f, 0), new Vector3(198, 0.2f, 18));
            Road(new Vector3(0, -0.1f, 0), new Vector3(18, 0.2f, 338));

            Road(new Vector3(72, -0.1f, -121), new Vector3(34, 0.2f, 23));

            for (int z = -150; z <= 150; z += 12)
            {
                if (Mathf.Abs(z) < 15)
                    continue;

                Mark(new Vector3(90, 0.015f, z), false);
                Mark(new Vector3(-90, 0.015f, z), false);
                Mark(new Vector3(0, 0.015f, z), false);
            }

            for (int x = -84; x <= 84; x += 12)
            {
                if (Mathf.Abs(x) < 12)
                    continue;

                Mark(new Vector3(x, 0.015f, 160), true);
                Mark(new Vector3(x, 0.015f, -160), true);
                Mark(new Vector3(x, 0.015f, 0), true);
            }

            BuildParking();
            BuildBuildings();
            BuildScenery();
            BuildStops();
            BuildSignals();
            BuildTraffic();

            for (int z = -145; z <= 145; z += 38)
            {
                StreetLamp(new Vector3(103, 0, z));
                StreetLamp(new Vector3(-103, 0, z));
            }

            Sign(new Vector3(102, 0, -95),
                "KEEP LEFT\nSPEED 50", Quaternion.Euler(0, 180, 0));

            Sign(new Vector3(-103, 0, 90),
                "HORN OK\nDRIVE SAFE", Quaternion.identity);

            Sign(new Vector3(36, 0, 174),
                "SAHYADRI ROAD\nBUS TERMINAL  →",
                Quaternion.Euler(0, 180, 0));
        }

        public static Material Material(
            Color color, float smoothness = 0.15f, bool emission = false)
        {
            Material result = new Material(Shader.Find("Standard"));
            result.color = color;
            result.SetFloat("_Glossiness", smoothness);

            if (emission)
            {
                result.EnableKeyword("_EMISSION");
                result.SetColor("_EmissionColor", color * 1.8f);
            }

            return result;
        }

        Material Cached(Color color)
        {
            string key = ColorUtility.ToHtmlStringRGBA(color);

            if (!materialCache.TryGetValue(key, out Material result))
            {
                result = Material(color);
                materialCache.Add(key, result);
            }

            return result;
        }

        public static GameObject Part(
            string name,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material material,
            bool solid = false,
            PrimitiveType type = PrimitiveType.Cube)
        {
            GameObject result = GameObject.CreatePrimitive(type);
            result.name = name;
            result.transform.SetParent(parent, false);
            result.transform.localPosition = localPosition;
            result.transform.localScale = localScale;

            Renderer renderer = result.GetComponent<Renderer>();
            renderer.sharedMaterial = material;

            Collider collider = result.GetComponent<Collider>();

            if (!solid && collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            return result;
        }

        void Road(Vector3 position, Vector3 scale)
        {
            Part("Road", worldRoot, position, scale, asphalt, true);
        }

        void Mark(Vector3 position, bool horizontal)
        {
            Part("Lane Dash", worldRoot, position,
                horizontal
                    ? new Vector3(5, 0.02f, 0.17f)
                    : new Vector3(0.17f, 0.02f, 5),
                white);
        }

        void BuildParking()
        {
            Material green = Material(
                new Color(0.15f, 0.7f, 0.35f), 0.1f, true);

            Part("Parking Target", worldRoot,
                ParkingPosition + Vector3.up * 0.025f,
                new Vector3(3.6f, 0.025f, 10f), green);

            Sign(new Vector3(59, 0, -113),
                "DEPOT\nPARK NORTH ↑",
                Quaternion.Euler(0, 180, 0));
        }

        void BuildBuildings()
        {
            Color[] colors =
            {
                new Color(0.76f, 0.55f, 0.35f),
                new Color(0.76f, 0.72f, 0.58f),
                new Color(0.46f, 0.66f, 0.69f),
                new Color(0.70f, 0.53f, 0.53f),
                new Color(0.65f, 0.69f, 0.50f)
            };

            for (int x = -60; x <= 60; x += 30)
            {
                if (x == 0)
                    continue;

                for (int z = -125; z <= 125; z += 35)
                {
                    if (Mathf.Abs(z) < 25)
                        continue;

                    // Leave the parking area unobstructed.
                    if (x > 35 && z < -90)
                        continue;

                    float height = z > 30
                        ? Random.Range(4f, 9f)
                        : Random.Range(9f, 22f);

                    Material facade = Cached(
                        colors[Random.Range(0, colors.Length)]);

                    Part("Building", worldRoot,
                        new Vector3(x, height / 2f, z),
                        new Vector3(17, height, 20),
                        facade, true);

                    Part("Roof Trim", worldRoot,
                        new Vector3(x, height + 0.12f, z),
                        new Vector3(18, 0.25f, 21),
                        concrete);

                    for (int floor = 0; floor < (int)(height / 3f); floor++)
                    {
                        Part("Window Row", worldRoot,
                            new Vector3(x, 2 + floor * 3, z - 10.02f),
                            new Vector3(12, 1.1f, 0.05f),
                            Cached(new Color(0.12f, 0.22f, 0.27f)));
                    }
                }
            }

            Sign(new Vector3(-47, 0, -112),
                "SAHYADRI MARKET\nTEA • FOOD • REPAIRS",
                Quaternion.identity);
        }

        void BuildScenery()
        {
            Material trunk = Cached(new Color(0.28f, 0.17f, 0.08f));
            Material leaves = Cached(new Color(0.12f, 0.30f, 0.12f));

            for (int i = 0; i < 70; i++)
            {
                float x = Random.Range(125f, 240f)
                    * (i % 2 == 0 ? -1f : 1f);

                float z = Random.Range(-260f, 260f);

                Part("Tree Trunk", worldRoot,
                    new Vector3(x, 2, z), new Vector3(0.65f, 4, 0.65f),
                    trunk, false, PrimitiveType.Cylinder);

                Part("Tree Crown", worldRoot,
                    new Vector3(x, 5, z), new Vector3(5, 6, 5),
                    leaves, false, PrimitiveType.Sphere);
            }

            Material mountain = Cached(new Color(0.28f, 0.34f, 0.25f));

            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI * 2f / 12f;

                Part("Distant Hill", worldRoot,
                    new Vector3(
                        Mathf.Sin(angle) * 470f,
                        -25f,
                        Mathf.Cos(angle) * 470f),
                    new Vector3(
                        Random.Range(180f, 270f),
                        Random.Range(130f, 220f),
                        Random.Range(170f, 240f)),
                    mountain, false, PrimitiveType.Sphere);
            }
        }

        void BuildStops()
        {
            Stops = new[]
            {
                NewStop("Market Road", new Vector3(86, 0, -75), Vector3.forward),
                NewStop("Village School", new Vector3(86, 0, 82), Vector3.forward),
                NewStop("Hill View", new Vector3(0, 0, 156), Vector3.left),
                NewStop("Temple Junction", new Vector3(-86, 0, 80), Vector3.back),
                NewStop("Industrial Estate", new Vector3(-86, 0, -80), Vector3.back),
                NewStop("Central Depot", new Vector3(0, 0, -156), Vector3.right)
            };

            for (int i = 0; i < Stops.Length; i++)
            {
                Stop stop = Stops[i];

                Transform root = new GameObject(
                    "Stop " + stop.Name).transform;

                root.SetParent(worldRoot, false);
                root.position = stop.PavementPosition;
                root.rotation = Quaternion.LookRotation(stop.Forward);

                Part("Platform", root,
                    new Vector3(-0.7f, 0.12f, 0),
                    new Vector3(3, 0.24f, 8), concrete, true);

                Part("Shelter Roof", root,
                    new Vector3(-0.9f, 2.9f, 0),
                    new Vector3(3.5f, 0.18f, 7),
                    Cached(new Color(0.13f, 0.32f, 0.53f)));

                for (int side = -1; side <= 1; side += 2)
                {
                    Part("Shelter Post", root,
                        new Vector3(-1.8f, 1.5f, side * 2.8f),
                        new Vector3(0.12f, 3f, 0.12f), dark);
                }

                Sign(stop.PavementPosition + stop.Forward * 4.5f,
                    "BUS STOP\n" + stop.Name,
                    Quaternion.LookRotation(-stop.Forward));

                Part("Stop Road Marker", worldRoot,
                    stop.LanePosition + Vector3.up * 0.025f,
                    stop.Forward.z != 0
                        ? new Vector3(2.8f, 0.025f, 9f)
                        : new Vector3(9f, 0.025f, 2.8f),
                    Cached(new Color(0.85f, 0.62f, 0.12f)));

                for (int p = 0; p < 8; p++)
                {
                    Vector3 home = stop.PavementPosition
                        + stop.Forward * (-2.7f + p * 0.72f);

                    pedestrians.Add(CreatePedestrian(home, i, p));
                }
            }
        }

        Stop NewStop(string name, Vector3 lane, Vector3 forward)
        {
            Vector3 left = Vector3.Cross(forward, Vector3.up);

            return new Stop
            {
                Name = name,
                LanePosition = lane,
                Forward = forward,
                PavementPosition = lane + left * 8f
            };
        }

        Pedestrian CreatePedestrian(Vector3 position, int stop, int index)
        {
            Transform root = new GameObject("Passenger").transform;
            root.SetParent(worldRoot, false);
            root.position = position;

            Color[] shirts =
            {
                new Color(0.83f, 0.31f, 0.18f),
                new Color(0.2f, 0.4f, 0.75f),
                new Color(0.72f, 0.25f, 0.55f),
                new Color(0.84f, 0.77f, 0.61f)
            };

            Material skin = Cached(new Color(0.52f, 0.34f, 0.22f));
            Material trousers = Cached(new Color(0.10f, 0.13f, 0.18f));

            Part("Torso", root, new Vector3(0, 1.1f, 0),
                new Vector3(0.43f, 0.65f, 0.26f),
                Cached(shirts[index % shirts.Length]));

            Part("Head", root, new Vector3(0, 1.62f, 0),
                new Vector3(0.3f, 0.34f, 0.3f),
                skin, false, PrimitiveType.Sphere);

            Transform leftLeg = Part("Left Leg", root,
                new Vector3(-0.12f, 0.43f, 0),
                new Vector3(0.16f, 0.8f, 0.18f), trousers).transform;

            Transform rightLeg = Part("Right Leg", root,
                new Vector3(0.12f, 0.43f, 0),
                new Vector3(0.16f, 0.8f, 0.18f), trousers).transform;

            return new Pedestrian
            {
                Root = root,
                LeftLeg = leftLeg,
                RightLeg = rightLeg,
                Home = position,
                Target = position,
                StopIndex = stop
            };
        }

        public void ResetPassengers()
        {
            foreach (Pedestrian pedestrian in pedestrians)
            {
                pedestrian.Root.gameObject.SetActive(true);
                pedestrian.Root.position = pedestrian.Home;
                pedestrian.Moving = false;
                pedestrian.HideOnArrival = false;
                pedestrian.LeftLeg.localRotation = Quaternion.identity;
                pedestrian.RightLeg.localRotation = Quaternion.identity;
            }
        }

        public void AnimateTransfer(int stopIndex, bool boarding)
        {
            foreach (Pedestrian pedestrian in pedestrians)
            {
                if (pedestrian.StopIndex != stopIndex)
                    continue;

                pedestrian.Root.gameObject.SetActive(true);
                pedestrian.Moving = true;
                pedestrian.HideOnArrival = boarding;

                if (boarding)
                {
                    pedestrian.Target = game.Bus.PassengerDoorPosition;
                }
                else
                {
                    pedestrian.Root.position = game.Bus.PassengerDoorPosition;
                    pedestrian.Target = pedestrian.Home;
                }
            }
        }

        void BuildSignals()
        {
            foreach (float x in new[] { -99f, 99f })
            {
                Part("Traffic Signal Post", worldRoot,
                    new Vector3(x, 2, -10),
                    new Vector3(0.16f, 4, 0.16f), dark);

                Part("Traffic Signal Housing", worldRoot,
                    new Vector3(x, 4, -10),
                    new Vector3(0.55f, 1.25f, 0.45f), dark);

                Renderer lamp = Part("Signal Lamp", worldRoot,
                    new Vector3(x, 4.05f, -10.26f),
                    new Vector3(0.38f, 0.38f, 0.08f),
                    signalGreen, false, PrimitiveType.Sphere)
                    .GetComponent<Renderer>();

                signalLamps.Add(lamp);

                Renderer opposite = Part("Opposite Signal Lamp", worldRoot,
                    new Vector3(x, 4.05f, -9.74f),
                    new Vector3(0.38f, 0.38f, 0.08f),
                    signalGreen, false, PrimitiveType.Sphere)
                    .GetComponent<Renderer>();

                signalLamps.Add(opposite);
            }
        }

        void StreetLamp(Vector3 position)
        {
            Part("Streetlight Pole", worldRoot,
                position + Vector3.up * 4,
                new Vector3(0.12f, 8, 0.12f), dark);

            Renderer lamp = Part("Streetlight Head", worldRoot,
                position + Vector3.up * 8,
                new Vector3(1.2f, 0.18f, 0.7f), lampOff)
                .GetComponent<Renderer>();

            streetLamps.Add(lamp);
        }

        public void SetNight(bool night)
        {
            if (nightInitialized && lastNight == night)
                return;

            nightInitialized = true;
            lastNight = night;

            foreach (Renderer lamp in streetLamps)
                lamp.sharedMaterial = night ? lampOn : lampOff;
        }

        void Sign(Vector3 position, string text, Quaternion rotation)
        {
            Transform root = new GameObject("Road Sign").transform;
            root.SetParent(worldRoot, false);
            root.SetPositionAndRotation(position, rotation);

            Part("Sign Post", root, new Vector3(0, 1.6f, 0),
                new Vector3(0.11f, 3.2f, 0.11f), dark);

            Part("Sign Board", root, new Vector3(0, 3.1f, 0),
                new Vector3(6, 1.5f, 0.14f),
                Cached(new Color(0.04f, 0.27f, 0.16f)));

            GameObject label = new GameObject("Sign Text");
            label.transform.SetParent(root, false);
            label.transform.localPosition = new Vector3(0, 3.1f, -0.085f);
            label.transform.localRotation = Quaternion.Euler(0, 180, 0);

            TextMesh mesh = label.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.fontSize = 48;
            mesh.characterSize = 0.075f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = Color.white;
        }

        void BuildTraffic()
        {
            for (int i = 0; i < 12; i++)
            {
                int type = i % 4;

                float length = type == 1 ? 7f :
                    type == 2 ? 2f :
                    type == 3 ? 8f : 4.2f;

                float width = type == 2 ? 0.65f : 1.9f;
                float height = type == 1 || type == 3 ? 2.5f : 1.3f;

                GameObject root = new GameObject(
                    new[] { "AI Car", "AI Truck", "AI Bike", "AI Bus" }[type]);

                root.transform.SetParent(worldRoot, false);

                Rigidbody rigidbody = root.AddComponent<Rigidbody>();
                rigidbody.isKinematic = true;
                rigidbody.interpolation = RigidbodyInterpolation.Interpolate;

                BoxCollider collider = root.AddComponent<BoxCollider>();
                collider.center = new Vector3(0, height / 2f + 0.25f, 0);
                collider.size = new Vector3(width, height, length);

                Material paint = Cached(Color.HSVToRGB(
                    i / 12f, 0.48f, 0.72f));

                Part("Vehicle Body", root.transform,
                    new Vector3(0, height / 2f + 0.25f, 0),
                    new Vector3(width, height, length), paint);

                if (type != 2)
                {
                    Part("Windscreen", root.transform,
                        new Vector3(0, height * 0.8f, length * 0.5f + 0.01f),
                        new Vector3(width * 0.8f, height * 0.32f, 0.03f),
                        Cached(new Color(0.10f, 0.22f, 0.27f)));
                }

                TrafficVehicle vehicle = new TrafficVehicle
                {
                    Body = rigidbody,
                    Distance = 105f + i * 64f,
                    Speed = type == 2 ? 12f : type == 1 ? 8f : 10f,
                    Length = length
                };

                SampleLoop(vehicle.Distance,
                    out Vector3 position, out Vector3 forward);

                rigidbody.position = position;
                rigidbody.rotation = Quaternion.LookRotation(forward);

                traffic.Add(vehicle);
            }
        }

        void SampleLoop(float distance, out Vector3 position, out Vector3 forward)
        {
            float d = Mathf.Repeat(distance, LoopLength);

            if (d < 312f)
            {
                position = new Vector3(86, 0.1f, -156 + d);
                forward = Vector3.forward;
            }
            else if (d < 484f)
            {
                position = new Vector3(86 - (d - 312), 0.1f, 156);
                forward = Vector3.left;
            }
            else if (d < 796f)
            {
                position = new Vector3(-86, 0.1f, 156 - (d - 484));
                forward = Vector3.back;
            }
            else
            {
                position = new Vector3(-86 + (d - 796), 0.1f, -156);
                forward = Vector3.right;
            }
        }

        void FixedUpdate()
        {
            if (game == null || !game.Simulating)
                return;

            foreach (TrafficVehicle vehicle in traffic)
            {
                SampleLoop(vehicle.Distance,
                    out Vector3 position, out Vector3 forward);

                bool approachingRed = !NorthSouthGreen
                    && Mathf.Abs(position.x) > 80f
                    && ((forward.z > 0f && position.z > -22f && position.z < -8f)
                    || (forward.z < 0f && position.z < 22f && position.z > 8f));

                Vector3 origin = position
                    + Vector3.up * 1f
                    + forward * (vehicle.Length / 2f + 0.6f);

                bool blocked = Physics.Raycast(
                    origin, forward, 11f,
                    ~0, QueryTriggerInteraction.Ignore);

                if (!approachingRed && !blocked)
                    vehicle.Distance += vehicle.Speed * Time.fixedDeltaTime;

                SampleLoop(vehicle.Distance,
                    out position, out forward);

                vehicle.Body.MovePosition(position);

                vehicle.Body.MoveRotation(Quaternion.RotateTowards(
                    vehicle.Body.rotation,
                    Quaternion.LookRotation(forward),
                    100f * Time.fixedDeltaTime));
            }
        }

        void Update()
        {
            if (game == null || !game.Simulating)
                return;

            foreach (Renderer lamp in signalLamps)
                lamp.sharedMaterial = NorthSouthGreen
                    ? signalGreen : signalRed;

            foreach (Pedestrian pedestrian in pedestrians)
            {
                if (!pedestrian.Moving)
                    continue;

                Vector3 delta = pedestrian.Target - pedestrian.Root.position;
                delta.y = 0f;

                if (delta.magnitude < 0.15f)
                {
                    pedestrian.Moving = false;
                    pedestrian.LeftLeg.localRotation = Quaternion.identity;
                    pedestrian.RightLeg.localRotation = Quaternion.identity;

                    if (pedestrian.HideOnArrival)
                        pedestrian.Root.gameObject.SetActive(false);

                    continue;
                }

                pedestrian.Root.position +=
                    delta.normalized * Mathf.Min(
                        delta.magnitude, Time.deltaTime * 2.5f);

                pedestrian.Root.rotation = Quaternion.LookRotation(delta);

                float walk = Mathf.Sin(Time.time * 12f) * 25f;

                pedestrian.LeftLeg.localRotation =
                    Quaternion.Euler(walk, 0, 0);

                pedestrian.RightLeg.localRotation =
                    Quaternion.Euler(-walk, 0, 0);
            }
        }

        public float SpeedLimitAt(Vector3 position)
        {
            return Mathf.Abs(position.z) > 130f ? 70f : 50f;
        }
    }
}
