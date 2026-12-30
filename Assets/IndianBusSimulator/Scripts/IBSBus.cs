using UnityEngine;

namespace IndianBusSimulator
{
    public sealed class IBSBus : MonoBehaviour
    {
        public float SpeedKph => body == null
            ? 0f : body.velocity.magnitude * 3.6f;

        public float Fuel { get; private set; } = 100f;
        public bool DoorOpen { get; private set; }
        public string GearLabel => gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString();

        public float EngineRPM { get; private set; } = 650f;
        public float Throttle { get; private set; }
        public bool Horn { get; private set; }

        IBSGame game;
        Rigidbody body;
        Transform visuals;
        Transform doorPivot;

        readonly WheelCollider[] wheels = new WheelCollider[4];
        readonly Transform[] wheelMeshes = new Transform[4];

        Light[] headlights;
        Renderer[] brakeLights;
        Renderer[] indicators;

        Material bodyMaterial;
        Material darkMaterial;
        Material glassMaterial;
        Material redOff;
        Material redOn;
        Material amberOff;
        Material amberOn;

        float steering;
        float brake;
        float clutch;
        float collisionCooldown;
        float doorAngle;

        int gear = 1;
        int indicator;
        bool headlightOn;

        public Vector3 PassengerDoorPosition =>
            transform.TransformPoint(new Vector3(-2.2f, 0.2f, 2.4f));

        public void Build(IBSGame owner, int variant)
        {
            game = owner;

            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 11500f;
            body.drag = 0.025f;
            body.angularDrag = 1.1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode =
                CollisionDetectionMode.ContinuousDynamic;

            body.centerOfMass = new Vector3(0f, 0.85f, -0.15f);

            BoxCollider chassis = gameObject.AddComponent<BoxCollider>();
            chassis.center = new Vector3(0f, 1.7f, 0f);
            chassis.size = new Vector3(2.45f, 2.2f, 8.6f);

            darkMaterial = IBSWorld.Material(
                new Color(0.035f, 0.045f, 0.055f), 0.2f);

            glassMaterial = IBSWorld.Material(
                new Color(0.10f, 0.23f, 0.29f), 0.85f);

            redOff = IBSWorld.Material(new Color(0.18f, 0.015f, 0.01f));
            redOn = IBSWorld.Material(Color.red, 0.5f, true);
            amberOff = IBSWorld.Material(new Color(0.22f, 0.10f, 0.01f));
            amberOn = IBSWorld.Material(
                new Color(1f, 0.5f, 0.015f), 0.5f, true);

            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -1.12f : 1.12f;
                float z = i < 2 ? 2.65f : -2.65f;

                GameObject wheelObject = new GameObject("WheelCollider " + i);
                wheelObject.transform.SetParent(transform, false);
                wheelObject.transform.localPosition =
                    new Vector3(x, 0.68f, z);

                WheelCollider wheel =
                    wheelObject.AddComponent<WheelCollider>();

                wheel.radius = 0.48f;
                wheel.mass = 60f;
                wheel.suspensionDistance = 0.26f;
                wheel.wheelDampingRate = 2f;

                JointSpring spring = wheel.suspensionSpring;
                spring.spring = 110000f;
                spring.damper = 14000f;
                spring.targetPosition = 0.5f;
                wheel.suspensionSpring = spring;

                WheelFrictionCurve forward = wheel.forwardFriction;
                forward.stiffness = 1.3f;
                wheel.forwardFriction = forward;

                WheelFrictionCurve sideways = wheel.sidewaysFriction;
                sideways.stiffness = 1.8f;
                wheel.sidewaysFriction = sideways;

                wheels[i] = wheel;

                GameObject meshRoot = new GameObject("Wheel Visual " + i);
                meshRoot.transform.SetParent(transform, false);
                wheelMeshes[i] = meshRoot.transform;

                GameObject tyre = IBSWorld.Part(
                    "Tyre", meshRoot.transform, Vector3.zero,
                    new Vector3(0.96f, 0.18f, 0.96f),
                    darkMaterial, false, PrimitiveType.Cylinder);

                tyre.transform.localRotation = Quaternion.Euler(0, 0, 90);

                GameObject hub = IBSWorld.Part(
                    "Hub", meshRoot.transform,
                    new Vector3(x < 0f ? -0.19f : 0.19f, 0, 0),
                    new Vector3(0.49f, 0.02f, 0.49f),
                    IBSWorld.Material(Color.gray, 0.75f),
                    false, PrimitiveType.Cylinder);

                hub.transform.localRotation = Quaternion.Euler(0, 0, 90);
            }

            Configure(variant);
            gameObject.AddComponent<IBSAudio>().Initialize(this, owner);
        }

        public void Configure(int variant)
        {
            if (visuals != null)
            {
                visuals.gameObject.SetActive(false);
                Destroy(visuals.gameObject);
            }

            visuals = new GameObject("Bus Body").transform;
            visuals.SetParent(transform, false);

            Color paint = variant == 0
                ? new Color(0.05f, 0.43f, 0.62f)
                : variant == 1
                    ? new Color(0.56f, 0.06f, 0.14f)
                    : new Color(0.14f, 0.49f, 0.23f);

            if (bodyMaterial == null)
                bodyMaterial = IBSWorld.Material(paint, 0.6f);
            else
                bodyMaterial.color = paint;

            Material white = IBSWorld.Material(
                new Color(0.88f, 0.89f, 0.84f), 0.4f);

            Material seat = IBSWorld.Material(
                new Color(0.12f, 0.15f, 0.30f), 0.1f);

            IBSWorld.Part("Lower Body", visuals,
                new Vector3(0, 1.05f, 0),
                new Vector3(2.5f, 0.65f, 8.8f), bodyMaterial);

            IBSWorld.Part("Floor", visuals,
                new Vector3(0, 1.4f, 0),
                new Vector3(2.35f, 0.12f, 8.3f), darkMaterial);

            IBSWorld.Part("Roof", visuals,
                new Vector3(0, 3.0f, 0),
                new Vector3(2.55f, 0.16f, 8.85f), white);

            IBSWorld.Part("Rear", visuals,
                new Vector3(0, 2.15f, -4.3f),
                new Vector3(2.5f, 1.7f, 0.16f), bodyMaterial);

            IBSWorld.Part("Front Mask", visuals,
                new Vector3(0, 1.5f, 4.3f),
                new Vector3(2.5f, 0.75f, 0.15f), bodyMaterial);

            // The front window is intentionally open geometry so the
            // cockpit view is unobstructed without custom glass shaders.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 8; i++)
                {
                    float z = -3.6f + i * 1.05f;

                    // Leave a doorway on the left-front side.
                    if (side == -1 && i >= 5)
                        continue;

                    IBSWorld.Part("Window", visuals,
                        new Vector3(side * 1.24f, 2.25f, z),
                        new Vector3(0.055f, 1.05f, 0.91f),
                        glassMaterial);

                    IBSWorld.Part("Window Pillar", visuals,
                        new Vector3(side * 1.25f, 2.18f, z - 0.5f),
                        new Vector3(0.09f, 1.5f, 0.09f),
                        bodyMaterial);
                }

                IBSWorld.Part("Livery Stripe", visuals,
                    new Vector3(side * 1.26f, 1.15f, -0.1f),
                    new Vector3(0.03f, 0.17f, 8.1f), white);
            }

            for (int row = 0; row < 6; row++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = -3.1f + row * 0.87f;
                    float x = side * 0.72f;

                    IBSWorld.Part("Seat Base", visuals,
                        new Vector3(x, 1.68f, z),
                        new Vector3(0.66f, 0.22f, 0.62f), seat);

                    IBSWorld.Part("Seat Back", visuals,
                        new Vector3(x, 2.02f, z - 0.25f),
                        new Vector3(0.66f, 0.7f, 0.13f), seat);

                    if (variant == 1 && row < 4)
                    {
                        IBSWorld.Part("Sleeper Bunk", visuals,
                            new Vector3(x, 2.58f, z),
                            new Vector3(0.7f, 0.12f, 0.82f), seat);
                    }
                }
            }

            IBSWorld.Part("Dashboard", visuals,
                new Vector3(0.48f, 1.91f, 3.45f),
                new Vector3(1.35f, 0.38f, 0.72f), darkMaterial);

            GameObject steeringWheel = IBSWorld.Part(
                "Steering Wheel", visuals,
                new Vector3(0.65f, 2.1f, 3.0f),
                new Vector3(0.48f, 0.05f, 0.48f),
                darkMaterial, false, PrimitiveType.Cylinder);

            steeringWheel.transform.localRotation =
                Quaternion.Euler(40f, 0, 0);

            IBSWorld.Part("Driver Seat", visuals,
                new Vector3(0.65f, 1.75f, 2.22f),
                new Vector3(0.65f, 0.2f, 0.65f), seat);

            doorPivot = new GameObject("Door Hinge").transform;
            doorPivot.SetParent(visuals, false);
            doorPivot.localPosition = new Vector3(-1.27f, 1.65f, 3.55f);

            IBSWorld.Part("Passenger Door", doorPivot,
                new Vector3(0, 0.1f, -0.55f),
                new Vector3(0.08f, 1.55f, 1.1f),
                glassMaterial);

            doorAngle = 0f;
            DoorOpen = false;

            headlights = new Light[2];
            brakeLights = new Renderer[2];
            indicators = new Renderer[4];

            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.85f : 0.85f;

                IBSWorld.Part("Headlamp", visuals,
                    new Vector3(x, 1.15f, 4.4f),
                    new Vector3(0.42f, 0.2f, 0.06f),
                    IBSWorld.Material(new Color(1f, 0.95f, 0.75f)));

                GameObject lamp = new GameObject("Headlight");
                lamp.transform.SetParent(visuals, false);
                lamp.transform.localPosition =
                    new Vector3(x, 1.3f, 4.42f);

                lamp.transform.localRotation = Quaternion.Euler(7f, 0, 0);

                Light light = lamp.AddComponent<Light>();
                light.type = LightType.Spot;
                light.range = 85f;
                light.spotAngle = 62f;
                light.intensity = 3f;
                light.color = new Color(1f, 0.95f, 0.8f);
                light.shadows = LightShadows.None;
                light.enabled = headlightOn;
                headlights[i] = light;

                brakeLights[i] = IBSWorld.Part(
                    "Brake Light", visuals,
                    new Vector3(x, 1.25f, -4.41f),
                    new Vector3(0.3f, 0.25f, 0.05f),
                    redOff).GetComponent<Renderer>();

                indicators[i] = IBSWorld.Part(
                    "Front Indicator", visuals,
                    new Vector3(x, 1.55f, 4.41f),
                    new Vector3(0.18f, 0.12f, 0.05f),
                    amberOff).GetComponent<Renderer>();

                indicators[i + 2] = IBSWorld.Part(
                    "Rear Indicator", visuals,
                    new Vector3(x, 1.58f, -4.41f),
                    new Vector3(0.18f, 0.12f, 0.05f),
                    amberOff).GetComponent<Renderer>();
            }

            IBSWorld.Part("Minimap Marker", visuals,
                new Vector3(0, 3.12f, 1.9f),
                new Vector3(1.3f, 0.03f, 1.6f),
                IBSWorld.Material(Color.yellow, 0.2f, true));
        }

        void Update()
        {
            if (body == null)
                return;

            collisionCooldown = Mathf.Max(
                0f, collisionCooldown - Time.deltaTime);

            bool active = game.Simulating;

            Throttle = active && Input.GetKey(KeyCode.W) && Fuel > 0f
                ? 1f : 0f;

            brake = active && Input.GetKey(KeyCode.S) ? 1f : 0f;

            if (!active)
                brake = 1f;

            clutch = active && Input.GetKey(KeyCode.LeftShift)
                ? 1f : 0f;

            Horn = active && Input.GetKey(KeyCode.H);

            if (active)
            {
                float targetSteer = Input.GetAxisRaw("Horizontal");

                steering = Mathf.MoveTowards(
                    steering, targetSteer, Time.deltaTime * 2.2f);

                if (Input.GetKeyDown(KeyCode.O) && SpeedKph < 2f)
                    DoorOpen = !DoorOpen;

                if (Input.GetKeyDown(KeyCode.L))
                    headlightOn = !headlightOn;

                if (Input.GetKeyDown(KeyCode.Z))
                    indicator = indicator == -1 ? 0 : -1;

                if (Input.GetKeyDown(KeyCode.X))
                    indicator = indicator == 1 ? 0 : 1;

                if (Input.GetKeyDown(KeyCode.R) && SpeedKph < 2f)
                    gear = gear < 0 ? 1 : -1;

                if (!game.Automatic && clutch > 0.9f)
                {
                    if (Input.GetKeyDown(KeyCode.E))
                        gear = Mathf.Clamp(gear + 1, -1, 6);

                    if (Input.GetKeyDown(KeyCode.Q))
                        gear = Mathf.Clamp(gear - 1, -1, 6);
                }

                if (game.Automatic && gear >= 0)
                    gear = Mathf.Clamp(1 + (int)(SpeedKph / 18f), 1, 6);
            }

            float ratio = GearRatio(gear);

            EngineRPM = Mathf.Clamp(
                650f + SpeedKph * Mathf.Abs(ratio) * 21f
                + Throttle * clutch * 1700f,
                650f, 3000f);

            Fuel = Mathf.Max(
                0f,
                Fuel - Time.deltaTime
                * (active ? 0.0007f + Throttle * 0.003f : 0f));

            doorAngle = Mathf.MoveTowards(
                doorAngle, DoorOpen ? -95f : 0f,
                Time.deltaTime * 110f);

            if (doorPivot != null)
                doorPivot.localRotation = Quaternion.Euler(0, doorAngle, 0);

            foreach (Light light in headlights)
                light.enabled = headlightOn;

            bool braking = brake > 0.1f
                || (active && Input.GetKey(KeyCode.Space));

            foreach (Renderer renderer in brakeLights)
                renderer.sharedMaterial = braking ? redOn : redOff;

            bool blink = Mathf.Repeat(Time.time, 0.85f) < 0.42f;

            for (int i = 0; i < indicators.Length; i++)
            {
                bool left = i % 2 == 0;
                bool lit = blink
                    && ((left && indicator == -1)
                        || (!left && indicator == 1));

                indicators[i].sharedMaterial = lit ? amberOn : amberOff;
            }

            for (int i = 0; i < wheels.Length; i++)
            {
                wheels[i].GetWorldPose(out Vector3 position, out Quaternion rotation);
                wheelMeshes[i].SetPositionAndRotation(position, rotation);
            }
        }

        void FixedUpdate()
        {
            if (body == null)
                return;

            float maxSteer = Mathf.Lerp(
                34f, 10f, Mathf.Clamp01(SpeedKph / 90f));

            wheels[0].steerAngle = steering * maxSteer;
            wheels[1].steerAngle = steering * maxSteer;

            float wetGrip = game.CurrentWeather == Weather.Rain ? 0.76f : 1f;

            bool serviceBrake = DoorOpen || !game.Simulating;

            float drive = serviceBrake || gear == 0 || Fuel <= 0f
                ? 0f
                : Throttle * (1f - clutch);

            float torque = 1450f * GearRatio(gear) * drive;

            if (SpeedKph > 105f)
                torque = 0f;

            for (int i = 0; i < wheels.Length; i++)
            {
                WheelCollider wheel = wheels[i];

                wheel.motorTorque = i >= 2 ? torque : 0f;

                float braking = Mathf.Max(
                    brake, serviceBrake ? 1f : 0f) * 22000f;

                if (game.Simulating
                    && Input.GetKey(KeyCode.Space)
                    && i >= 2)
                {
                    braking = 35000f;
                }

                wheel.brakeTorque = braking;

                WheelFrictionCurve friction = wheel.sidewaysFriction;
                friction.stiffness = 1.8f * wetGrip;
                wheel.sidewaysFriction = friction;

                friction = wheel.forwardFriction;
                friction.stiffness = 1.3f * wetGrip;
                wheel.forwardFriction = friction;
            }

            ApplyAntiRoll(wheels[0], wheels[1]);
            ApplyAntiRoll(wheels[2], wheels[3]);

            Vector3 velocity = body.velocity;

            body.AddForce(
                -velocity * velocity.magnitude * 2f,
                ForceMode.Force);
        }

        float GearRatio(int value)
        {
            switch (value)
            {
                case -1: return -4.5f;
                case 0: return 0f;
                case 1: return 4.8f;
                case 2: return 3.0f;
                case 3: return 2.0f;
                case 4: return 1.45f;
                case 5: return 1.08f;
                default: return 0.86f;
            }
        }

        void ApplyAntiRoll(WheelCollider left, WheelCollider right)
        {
            bool leftGrounded = left.GetGroundHit(out WheelHit leftHit);
            bool rightGrounded = right.GetGroundHit(out WheelHit rightHit);

            float leftTravel = 1f;
            float rightTravel = 1f;

            if (leftGrounded)
            {
                leftTravel = Mathf.Clamp01(
                    (-left.transform.InverseTransformPoint(leftHit.point).y
                    - left.radius) / left.suspensionDistance);
            }

            if (rightGrounded)
            {
                rightTravel = Mathf.Clamp01(
                    (-right.transform.InverseTransformPoint(rightHit.point).y
                    - right.radius) / right.suspensionDistance);
            }

            float force = (leftTravel - rightTravel) * 22000f;

            if (leftGrounded)
            {
                body.AddForceAtPosition(
                    left.transform.up * -force,
                    left.transform.position);
            }

            if (rightGrounded)
            {
                body.AddForceAtPosition(
                    right.transform.up * force,
                    right.transform.position);
            }
        }

        public void ResetVehicle(Vector3 position, Quaternion rotation)
        {
            if (body == null)
                return;

            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = position;
            body.rotation = rotation;

            transform.SetPositionAndRotation(position, rotation);

            gear = 1;
            steering = 0f;
            DoorOpen = false;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (game == null || collisionCooldown > 0f)
                return;

            // Ignore ordinary landing contact with the road/ground.
            if (collision.contactCount > 0
                && collision.GetContact(0).normal.y > 0.7f)
                return;

            collisionCooldown = 2f;
            game.CollisionPenalty(collision.relativeVelocity.magnitude);
        }
    }
}
