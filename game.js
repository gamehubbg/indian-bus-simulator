import * as THREE from 'three';

// ---------------------------------------------------------------------------
// Constants & Configuration
// ---------------------------------------------------------------------------
const BUS_NAMES = ['Deccan Luxury', 'Konkan Sleeper', 'Bharat City'];
const BUS_COLORS = [0x0d6e9e, 0x8f0f24, 0x247d3b];
const MODE_NAMES = [
  'Career',
  'Free Roam',
  'Highway Distance',
  'City Service',
  'Parking Challenge',
  'Passenger Transport',
];
const WEATHER_NAMES = ['Sunny', 'Cloudy', 'Rain', 'Fog'];
const QUALITY_NAMES = ['Low', 'Medium', 'High'];

const GEAR_RATIOS = {
  '-1': -4.5,
  '0': 0,
  '1': 4.8,
  '2': 3.0,
  '3': 2.0,
  '4': 1.45,
  '5': 1.08,
  '6': 0.86,
};

const LOOP_LENGTH = 968;
const PARKING_POS = new THREE.Vector3(64, 0, 121);
const SPAWN_POS = new THREE.Vector3(86, 0, 135);

// ---------------------------------------------------------------------------
// Seeded PRNG (deterministic world matching Unity's Random.InitState(2048))
// ---------------------------------------------------------------------------
function createRng(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

// ---------------------------------------------------------------------------
// Synthesized Web Audio (IBSAudio equivalent)
// ---------------------------------------------------------------------------
class BusAudio {
  constructor() {
    this.ctx = null;
    this.master = null;
    this.engineOsc1 = null;
    this.engineOsc2 = null;
    this.engineGain = null;
    this.hornOscA = null;
    this.hornOscB = null;
    this.hornGain = null;
    this.rainGain = null;
    this.initialized = false;
  }

  ensure() {
    if (this.initialized) {
      if (this.ctx && this.ctx.state === 'suspended') {
        this.ctx.resume().catch(() => {});
      }
      return;
    }
    const AudioCtx = window.AudioContext || window.webkitAudioContext;
    if (!AudioCtx) return;

    this.ctx = new AudioCtx();
    this.master = this.ctx.createGain();
    this.master.gain.value = 0.35;
    this.master.connect(this.ctx.destination);

    // Engine oscillators
    this.engineGain = this.ctx.createGain();
    this.engineGain.gain.value = 0;

    const engineFilter = this.ctx.createBiquadFilter();
    engineFilter.type = 'lowpass';
    engineFilter.frequency.value = 260;

    this.engineOsc1 = this.ctx.createOscillator();
    this.engineOsc1.type = 'sawtooth';
    this.engineOsc1.frequency.value = 35;

    this.engineOsc2 = this.ctx.createOscillator();
    this.engineOsc2.type = 'triangle';
    this.engineOsc2.frequency.value = 70;

    const g1 = this.ctx.createGain();
    g1.gain.value = 0.35;
    const g2 = this.ctx.createGain();
    g2.gain.value = 0.25;

    this.engineOsc1.connect(g1).connect(engineFilter);
    this.engineOsc2.connect(g2).connect(engineFilter);
    engineFilter.connect(this.engineGain).connect(this.master);

    this.engineOsc1.start();
    this.engineOsc2.start();

    // Dual-tone horn (330 Hz + 415 Hz)
    this.hornGain = this.ctx.createGain();
    this.hornGain.gain.value = 0;
    this.hornOscA = this.ctx.createOscillator();
    this.hornOscB = this.ctx.createOscillator();
    this.hornOscA.type = 'sawtooth';
    this.hornOscB.type = 'sawtooth';
    this.hornOscA.frequency.value = 330;
    this.hornOscB.frequency.value = 415;

    const hornFilter = this.ctx.createBiquadFilter();
    hornFilter.type = 'bandpass';
    hornFilter.frequency.value = 520;
    hornFilter.Q.value = 1.4;

    this.hornOscA.connect(hornFilter);
    this.hornOscB.connect(hornFilter);
    hornFilter.connect(this.hornGain).connect(this.master);
    this.hornOscA.start();
    this.hornOscB.start();

    // Rain noise buffer
    const bufSize = this.ctx.sampleRate * 2;
    const noiseBuf = this.ctx.createBuffer(1, bufSize, this.ctx.sampleRate);
    const data = noiseBuf.getChannelData(0);
    for (let i = 0; i < bufSize; i++) data[i] = Math.random() * 2 - 1;

    const rainSrc = this.ctx.createBufferSource();
    rainSrc.buffer = noiseBuf;
    rainSrc.loop = true;

    const rainFilter = this.ctx.createBiquadFilter();
    rainFilter.type = 'bandpass';
    rainFilter.frequency.value = 1600;
    rainFilter.Q.value = 0.6;

    this.rainGain = this.ctx.createGain();
    this.rainGain.gain.value = 0;
    rainSrc.connect(rainFilter).connect(this.rainGain).connect(this.master);
    rainSrc.start();

    this.initialized = true;
  }

  update({ simulating, rpm, throttle, horn, raining, volume }) {
    if (!this.initialized || !this.ctx) return;
    const now = this.ctx.currentTime;
    this.master.gain.setTargetAtTime(volume * 0.55, now, 0.05);

    const freq = Math.max(24, (rpm / 60) * 3.0);
    this.engineOsc1.frequency.setTargetAtTime(freq, now, 0.05);
    this.engineOsc2.frequency.setTargetAtTime(freq * 2.0, now, 0.05);

    const engLevel = simulating ? 0.16 + throttle * 0.16 : 0;
    this.engineGain.gain.setTargetAtTime(engLevel, now, 0.06);
    this.hornGain.gain.setTargetAtTime(simulating && horn ? 0.22 : 0, now, 0.02);
    this.rainGain.gain.setTargetAtTime(simulating && raining ? 0.16 : 0, now, 0.2);
  }
}

// ---------------------------------------------------------------------------
// DOM Helpers
// ---------------------------------------------------------------------------
const $ = (id) => document.getElementById(id);
const ui = {
  container: $('game-container'),
  menuOverlay: $('menu-overlay'),
  hud: $('hud'),
  busName: $('bus-name'),
  modeName: $('mode-name'),
  weatherName: $('weather-name'),
  prevBus: $('prev-bus'),
  nextBus: $('next-bus'),
  changeMode: $('change-mode'),
  changeWeather: $('change-weather'),
  autoToggle: $('auto-toggle'),
  volumeSlider: $('volume-slider'),
  graphicsBtn: $('graphics-btn'),
  playBtn: $('play-btn'),
  newSessionBtn: $('new-session-btn'),
  objective: $('objective-text'),
  money: $('money-val'),
  pax: $('pax-val'),
  sat: $('sat-val'),
  clock: $('clock-val'),
  speed: $('speed-val'),
  gear: $('gear-val'),
  fuel: $('fuel-val'),
  trans: $('trans-val'),
  door: $('door-val'),
  indLights: $('ind-lights'),
  indLeft: $('ind-left'),
  indRight: $('ind-right'),
  indSignal: $('ind-signal'),
  toast: $('toast'),
  minimap: $('minimap'),
  mobilePad: $('mobile-pad'),
  errorBanner: $('error-banner'),
  errorMsg: $('error-message'),
};

// ---------------------------------------------------------------------------
// Game State
// ---------------------------------------------------------------------------
const state = {
  playing: false,
  paused: false,
  selectedBus: 0,
  selectedMode: 0,
  selectedWeather: 0,
  quality: 1,
  automatic: true,
  volume: 0.55,

  cockpit: false,
  carrying: false,
  completed: false,
  targetStop: 0,
  passengers: 0,
  serviceRemaining: 0,
  messageRemaining: 0,
  distanceMetres: 0,
  money: 2500,
  satisfaction: 100,
  timeOfDay: 9.0,
  simTime: 0,

  // Bus physics
  busPos: SPAWN_POS.clone(),
  busYaw: 0, // 0 = facing North (-Z)
  busSpeed: 0, // m/s signed (+ forward, - reverse)
  steering: 0,
  gear: 1,
  fuel: 100,
  rpm: 650,
  throttle: 0,
  brake: 0,
  handbrake: false,
  doorOpen: false,
  doorAngle: 0,
  headlightOn: false,
  indicator: 0, // -1 left, 0 off, 1 right
  collisionCooldown: 0,
  previousZ: SPAWN_POS.z,
  lastPos: SPAWN_POS.clone(),
};

const keys = new Set();
const touchKeys = new Set();
let hornButtonHeld = false;

function isDown(...codes) {
  for (const c of codes) {
    if (keys.has(c) || touchKeys.has(c)) return true;
  }
  return false;
}

// ---------------------------------------------------------------------------
// Three.js Setup
// ---------------------------------------------------------------------------
let renderer, scene, camera, sunLight, hemiLight;
let busGroup, busVisuals, doorPivot;
let busWheels = [];
let busHeadlights = [];
let busBrakeMats = [];
let busIndicatorMats = [];
let busBodyMat = null;

let stops = [];
let pedestrians = [];
let traffic = [];
let buildingBoxes = [];
let streetLampMats = [];
let signalLampMats = [];
let rainSystem = null;
let parkingMarkerMat = null;

const audio = new BusAudio();

function makeSignTexture(text) {
  const c = document.createElement('canvas');
  c.width = 512;
  c.height = 160;
  const ctx = c.getContext('2d');
  ctx.fillStyle = '#0a4529';
  ctx.fillRect(0, 0, c.width, c.height);
  ctx.strokeStyle = '#ffffff';
  ctx.lineWidth = 8;
  ctx.strokeRect(8, 8, c.width - 16, c.height - 16);

  ctx.fillStyle = '#ffffff';
  ctx.font = 'bold 42px sans-serif';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  const lines = text.split('\n');
  lines.forEach((line, idx) => {
    const y = c.height / 2 + (idx - (lines.length - 1) / 2) * 52;
    ctx.fillText(line, c.width / 2, y);
  });

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function addBox(parent, w, h, d, color, x, y, z, opts = {}) {
  const geo = new THREE.BoxGeometry(w, h, d);
  const mat =
    opts.material ||
    new THREE.MeshStandardMaterial({
      color,
      roughness: opts.roughness ?? 0.85,
      metalness: opts.metalness ?? 0.05,
      emissive: opts.emissive ?? 0x000000,
      emissiveIntensity: opts.emissiveIntensity ?? 0,
    });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.set(x, y, z);
  mesh.castShadow = opts.castShadow ?? false;
  mesh.receiveShadow = opts.receiveShadow ?? true;
  parent.add(mesh);
  return mesh;
}

function addRoadSign(parent, x, z, text, rotY = 0) {
  const root = new THREE.Group();
  root.position.set(x, 0, z);
  root.rotation.y = rotY;
  parent.add(root);

  addBox(root, 0.14, 3.2, 0.14, 0x1a1e22, 0, 1.6, 0);
  const boardGeo = new THREE.BoxGeometry(6, 1.5, 0.14);
  const faceMat = new THREE.MeshStandardMaterial({
    map: makeSignTexture(text),
    roughness: 0.5,
  });
  const sideMat = new THREE.MeshStandardMaterial({ color: 0x0a4529, roughness: 0.6 });
  const board = new THREE.Mesh(boardGeo, [
    sideMat, sideMat, sideMat, sideMat, faceMat, faceMat,
  ]);
  board.position.set(0, 3.1, 0);
  root.add(board);
}

// ---------------------------------------------------------------------------
// World Construction (IBSWorld equivalent)
// ---------------------------------------------------------------------------
function buildWorld() {
  const rng = createRng(2048);
  const world = new THREE.Group();
  scene.add(world);

  const asphaltMat = new THREE.MeshStandardMaterial({ color: 0x222528, roughness: 0.92 });
  const grassMat = new THREE.MeshStandardMaterial({ color: 0x4a632b, roughness: 0.98 });
  const concreteMat = new THREE.MeshStandardMaterial({ color: 0x8a877a, roughness: 0.9 });
  const dashMat = new THREE.MeshStandardMaterial({ color: 0xd9d4b0, roughness: 0.85 });

  // Ground
  addBox(world, 1500, 0.4, 1500, 0x4a632b, 0, -0.35, 0, { material: grassMat, receiveShadow: true });

  // Roads (perimeter loop + central cross + depot apron)
  const addRoad = (w, d, x, z) =>
    addBox(world, w, 0.2, d, 0x222528, x, -0.1, z, { material: asphaltMat, receiveShadow: true });

  addRoad(18, 338, 90, 0);
  addRoad(18, 338, -90, 0);
  addRoad(198, 18, 0, -160);
  addRoad(198, 18, 0, 160);
  addRoad(198, 18, 0, 0);
  addRoad(18, 338, 0, 0);
  addRoad(34, 23, 72, 121);

  // Lane dashes
  for (let z = -150; z <= 150; z += 12) {
    if (Math.abs(z) < 15) continue;
    addBox(world, 0.2, 0.02, 5, 0xd9d4b0, 90, 0.015, z, { material: dashMat });
    addBox(world, 0.2, 0.02, 5, 0xd9d4b0, -90, 0.015, z, { material: dashMat });
    addBox(world, 0.2, 0.02, 5, 0xd9d4b0, 0, 0.015, z, { material: dashMat });
  }
  for (let x = -84; x <= 84; x += 12) {
    if (Math.abs(x) < 12) continue;
    addBox(world, 5, 0.02, 0.2, 0xd9d4b0, x, 0.015, -160, { material: dashMat });
    addBox(world, 5, 0.02, 0.2, 0xd9d4b0, x, 0.015, 160, { material: dashMat });
    addBox(world, 5, 0.02, 0.2, 0xd9d4b0, x, 0.015, 0, { material: dashMat });
  }

  // Green Parking Target bay
  parkingMarkerMat = new THREE.MeshStandardMaterial({
    color: 0x26b359,
    emissive: 0x19803f,
    emissiveIntensity: 0.7,
    roughness: 0.6,
  });
  addBox(world, 3.6, 0.04, 10, 0x26b359, PARKING_POS.x, 0.025, PARKING_POS.z, {
    material: parkingMarkerMat,
  });
  addRoadSign(world, 59, 113, 'DEPOT\nPARK NORTH ↑', 0);

  // Buildings
  const facades = [0xc28c59, 0xc2b894, 0x75a8b0, 0xb38787, 0xa6b080];
  const winMat = new THREE.MeshStandardMaterial({ color: 0x1f3845, roughness: 0.25, metalness: 0.4 });
  buildingBoxes = [];

  for (let x = -60; x <= 60; x += 30) {
    if (x === 0) continue;
    for (let z = -125; z <= 125; z += 35) {
      if (Math.abs(z) < 25) continue;
      // Leave parking area unobstructed (south-east: x > 35, z > 90)
      if (x > 35 && z > 90) continue;

      const height = z < -30 ? 4 + rng() * 5 : 9 + rng() * 13;
      const color = facades[Math.floor(rng() * facades.length)];

      addBox(world, 17, height, 20, color, x, height / 2, z, {
        castShadow: true,
        receiveShadow: true,
      });
      addBox(world, 18, 0.28, 21, 0x8a877a, x, height + 0.14, z, {
        material: concreteMat,
      });

      const floors = Math.floor(height / 3);
      for (let f = 0; f < floors; f++) {
        addBox(world, 12, 1.1, 0.08, 0x1f3845, x, 2 + f * 3, z + 10.04, { material: winMat });
        addBox(world, 12, 1.1, 0.08, 0x1f3845, x, 2 + f * 3, z - 10.04, { material: winMat });
      }

      buildingBoxes.push({
        minX: x - 8.5,
        maxX: x + 8.5,
        minZ: z - 10,
        maxZ: z + 10,
      });
    }
  }

  addRoadSign(world, -47, 112, 'SAHYADRI MARKET\nTEA • FOOD • REPAIRS', 0);
  addRoadSign(world, 102, 95, 'KEEP LEFT\nSPEED 50', 0);
  addRoadSign(world, -103, -90, 'HORN OK\nDRIVE SAFE', Math.PI);
  addRoadSign(world, 36, -174, 'SAHYADRI ROAD\nBUS TERMINAL →', 0);

  // Trees
  const trunkMat = new THREE.MeshStandardMaterial({ color: 0x472b14, roughness: 0.95 });
  const leafMat = new THREE.MeshStandardMaterial({ color: 0x1f4d1f, roughness: 0.9 });
  const trunkGeo = new THREE.CylinderGeometry(0.32, 0.4, 4, 6);
  const leafGeo = new THREE.SphereGeometry(2.8, 7, 6);

  for (let i = 0; i < 70; i++) {
    const x = (125 + rng() * 115) * (i % 2 === 0 ? -1 : 1);
    const z = -260 + rng() * 520;
    const trunk = new THREE.Mesh(trunkGeo, trunkMat);
    trunk.position.set(x, 2, z);
    world.add(trunk);
    const crown = new THREE.Mesh(leafGeo, leafMat);
    crown.position.set(x, 5.2, z);
    crown.scale.set(1, 1.15, 1);
    world.add(crown);
  }

  // Distant decorative hills
  const hillMat = new THREE.MeshStandardMaterial({ color: 0x475740, roughness: 1 });
  const hillGeo = new THREE.SphereGeometry(1, 12, 8);
  for (let i = 0; i < 12; i++) {
    const angle = (i * Math.PI * 2) / 12;
    const hill = new THREE.Mesh(hillGeo, hillMat);
    hill.position.set(Math.sin(angle) * 470, -25, Math.cos(angle) * 470);
    hill.scale.set(90 + rng() * 45, 70 + rng() * 45, 85 + rng() * 40);
    world.add(hill);
  }

  // Bus Stops (6 stops matching Unity prototype)
  const stopDefs = [
    { name: 'Market Road', lane: new THREE.Vector3(86, 0, 75), fwd: new THREE.Vector3(0, 0, -1) },
    { name: 'Village School', lane: new THREE.Vector3(86, 0, -82), fwd: new THREE.Vector3(0, 0, -1) },
    { name: 'Hill View', lane: new THREE.Vector3(0, 0, -156), fwd: new THREE.Vector3(-1, 0, 0) },
    { name: 'Temple Junction', lane: new THREE.Vector3(-86, 0, -80), fwd: new THREE.Vector3(0, 0, 1) },
    { name: 'Industrial Estate', lane: new THREE.Vector3(-86, 0, 80), fwd: new THREE.Vector3(0, 0, 1) },
    { name: 'Central Depot', lane: new THREE.Vector3(0, 0, 156), fwd: new THREE.Vector3(1, 0, 0) },
  ];

  const shirtColors = [0xd44f2e, 0x3366bf, 0xb8408c, 0xd6c49c];
  const skinMat = new THREE.MeshStandardMaterial({ color: 0x855738, roughness: 0.85 });
  const trouserMat = new THREE.MeshStandardMaterial({ color: 0x1a212e, roughness: 0.9 });

  stops = stopDefs.map((def, i) => {
    const up = new THREE.Vector3(0, 1, 0);
    const left = new THREE.Vector3().crossVectors(up, def.fwd).normalize();
    const pavement = def.lane.clone().addScaledVector(left, 8);
    const yaw = Math.atan2(-def.fwd.x, -def.fwd.z);

    const root = new THREE.Group();
    root.position.copy(pavement);
    root.rotation.y = yaw;
    world.add(root);

    addBox(root, 3, 0.24, 8, 0x8a877a, -0.7, 0.12, 0, { material: concreteMat });
    addBox(root, 3.5, 0.18, 7, 0x215287, -0.9, 2.9, 0);
    addBox(root, 0.14, 3, 0.14, 0x1a1e22, -1.8, 1.5, 2.8);
    addBox(root, 0.14, 3, 0.14, 0x1a1e22, -1.8, 1.5, -2.8);

    const signPos = pavement.clone().addScaledVector(def.fwd, 4.5);
    addRoadSign(world, signPos.x, signPos.z, `BUS STOP\n${def.name}`, yaw);

    const markerW = Math.abs(def.fwd.z) > 0.5 ? 2.8 : 9;
    const markerD = Math.abs(def.fwd.z) > 0.5 ? 9 : 2.8;
    const markerMat = new THREE.MeshStandardMaterial({
      color: 0xd99e1f,
      emissive: 0x805a08,
      emissiveIntensity: 0.4,
      roughness: 0.7,
    });
    const marker = addBox(world, markerW, 0.04, markerD, 0xd99e1f, def.lane.x, 0.025, def.lane.z, {
      material: markerMat,
    });

    // Animated pedestrians waiting at stop
    for (let p = 0; p < 6; p++) {
      const home = pavement.clone().addScaledVector(def.fwd, -2.2 + p * 0.85);
      const pedRoot = new THREE.Group();
      pedRoot.position.copy(home);
      world.add(pedRoot);

      addBox(pedRoot, 0.42, 0.65, 0.26, shirtColors[p % shirtColors.length], 0, 1.1, 0);
      const head = new THREE.Mesh(new THREE.SphereGeometry(0.16, 8, 6), skinMat);
      head.position.set(0, 1.62, 0);
      pedRoot.add(head);
      const leftLeg = addBox(pedRoot, 0.15, 0.8, 0.17, 0x1a212e, -0.11, 0.42, 0, {
        material: trouserMat,
      });
      const rightLeg = addBox(pedRoot, 0.15, 0.8, 0.17, 0x1a212e, 0.11, 0.42, 0, {
        material: trouserMat,
      });

      pedestrians.push({
        root: pedRoot,
        leftLeg,
        rightLeg,
        home,
        target: home.clone(),
        stopIndex: i,
        moving: false,
        hideOnArrival: false,
      });
    }

    return {
      name: def.name,
      lane: def.lane,
      pavement,
      fwd: def.fwd,
      marker,
      markerMat,
    };
  });

  // Traffic Signals at central intersection
  signalLampMats = [];
  for (const sx of [-99, 99]) {
    addBox(world, 0.18, 4.2, 0.18, 0x1a1e22, sx, 2.1, 10);
    addBox(world, 0.58, 1.28, 0.46, 0x1a1e22, sx, 4.1, 10);
    const matA = new THREE.MeshStandardMaterial({ color: 0x00ff00, emissive: 0x00ff00, emissiveIntensity: 1.5 });
    const matB = new THREE.MeshStandardMaterial({ color: 0x00ff00, emissive: 0x00ff00, emissiveIntensity: 1.5 });
    const lampA = new THREE.Mesh(new THREE.SphereGeometry(0.22, 10, 8), matA);
    lampA.position.set(sx, 4.12, 10.28);
    world.add(lampA);
    const lampB = new THREE.Mesh(new THREE.SphereGeometry(0.22, 10, 8), matB);
    lampB.position.set(sx, 4.12, 9.72);
    world.add(lampB);
    signalLampMats.push(matA, matB);
  }

  // Streetlamps
  streetLampMats = [];
  for (let z = -145; z <= 145; z += 38) {
    for (const lx of [103, -103]) {
      addBox(world, 0.14, 8, 0.14, 0x1a1e22, lx, 4, z);
      const lMat = new THREE.MeshStandardMaterial({
        color: 0x544f30,
        emissive: 0xffd46b,
        emissiveIntensity: 0,
      });
      addBox(world, 1.2, 0.2, 0.7, 0x544f30, lx, 8, z, { material: lMat });
      streetLampMats.push(lMat);
    }
  }

  // AI Traffic (12 vehicles on left-hand perimeter loop)
  traffic = [];
  const winGlass = new THREE.MeshStandardMaterial({ color: 0x193845, roughness: 0.2, metalness: 0.5 });
  for (let i = 0; i < 12; i++) {
    const type = i % 4; // 0 car, 1 truck, 2 bike, 3 bus
    const length = type === 1 ? 7 : type === 2 ? 2 : type === 3 ? 8 : 4.2;
    const width = type === 2 ? 0.65 : 1.9;
    const height = type === 1 || type === 3 ? 2.5 : 1.3;

    const root = new THREE.Group();
    const color = new THREE.Color().setHSL(i / 12, 0.5, 0.55);
    addBox(root, width, height, length, color.getHex(), 0, height / 2 + 0.25, 0, {
      castShadow: true,
    });
    if (type !== 2) {
      addBox(root, width * 0.8, height * 0.34, 0.06, 0x193845, 0, height * 0.8, -length * 0.5 - 0.02, {
        material: winGlass,
      });
    }
    world.add(root);

    const dist = 105 + i * 64;
    const sample = sampleLoop(dist);
    root.position.copy(sample.pos);
    root.rotation.y = Math.atan2(-sample.fwd.x, -sample.fwd.z);

    traffic.push({
      root,
      distance: dist,
      speed: type === 2 ? 12 : type === 1 ? 8 : 10,
      length,
      width,
    });
  }

  // Rain particle system
  const rainCount = 1800;
  const positions = new Float32Array(rainCount * 3);
  for (let i = 0; i < rainCount; i++) {
    positions[i * 3] = (Math.random() - 0.5) * 60;
    positions[i * 3 + 1] = Math.random() * 26;
    positions[i * 3 + 2] = (Math.random() - 0.5) * 60;
  }
  const rainGeo = new THREE.BufferGeometry();
  rainGeo.setAttribute('position', new THREE.BufferAttribute(positions, 3));
  const rainMat = new THREE.PointsMaterial({
    color: 0xa6c7e6,
    size: 0.22,
    transparent: true,
    opacity: 0.65,
  });
  rainSystem = new THREE.Points(rainGeo, rainMat);
  rainSystem.visible = false;
  scene.add(rainSystem);
}

function sampleLoop(distance) {
  const d = ((distance % LOOP_LENGTH) + LOOP_LENGTH) % LOOP_LENGTH;
  if (d < 312) {
    return {
      pos: new THREE.Vector3(86, 0, 156 - d),
      fwd: new THREE.Vector3(0, 0, -1), // North
    };
  }
  if (d < 484) {
    return {
      pos: new THREE.Vector3(86 - (d - 312), 0, -156),
      fwd: new THREE.Vector3(-1, 0, 0), // West
    };
  }
  if (d < 796) {
    return {
      pos: new THREE.Vector3(-86, 0, -156 + (d - 484)),
      fwd: new THREE.Vector3(0, 0, 1), // South
    };
  }
  return {
    pos: new THREE.Vector3(-86 + (d - 796), 0, 156),
    fwd: new THREE.Vector3(1, 0, 0), // East
  };
}

// ---------------------------------------------------------------------------
// Player Bus Construction (IBSBus equivalent)
// ---------------------------------------------------------------------------
function buildBus() {
  busGroup = new THREE.Group();
  busGroup.position.copy(SPAWN_POS);
  scene.add(busGroup);

  // Wheels (outside busVisuals so they stay across variant switches)
  busWheels = [];
  const tyreMat = new THREE.MeshStandardMaterial({ color: 0x0f1215, roughness: 0.92 });
  const hubMat = new THREE.MeshStandardMaterial({ color: 0x8a8f94, roughness: 0.35, metalness: 0.7 });
  const tyreGeo = new THREE.CylinderGeometry(0.48, 0.48, 0.36, 16);
  tyreGeo.rotateZ(Math.PI / 2);
  const hubGeo = new THREE.CylinderGeometry(0.24, 0.24, 0.39, 12);
  hubGeo.rotateZ(Math.PI / 2);

  const wheelCoords = [
    [-1.12, 0.48, -2.65], // front left
    [1.12, 0.48, -2.65],  // front right
    [-1.12, 0.48, 2.65],  // rear left
    [1.12, 0.48, 2.65],   // rear right
  ];
  for (const [wx, wy, wz] of wheelCoords) {
    const pivot = new THREE.Group();
    pivot.position.set(wx, wy, wz);
    const spin = new THREE.Group();
    spin.add(new THREE.Mesh(tyreGeo, tyreMat));
    spin.add(new THREE.Mesh(hubGeo, hubMat));
    pivot.add(spin);
    busGroup.add(pivot);
    busWheels.push({ pivot, spin, isFront: wz < 0 });
  }

  configureBusVariant(state.selectedBus);
}

function configureBusVariant(variant) {
  if (busVisuals) busGroup.remove(busVisuals);
  busVisuals = new THREE.Group();
  busGroup.add(busVisuals);

  const paintHex = BUS_COLORS[variant] ?? BUS_COLORS[0];
  if (!busBodyMat) {
    busBodyMat = new THREE.MeshStandardMaterial({
      color: paintHex,
      roughness: 0.42,
      metalness: 0.25,
    });
  } else {
    busBodyMat.color.setHex(paintHex);
  }

  const darkMat = new THREE.MeshStandardMaterial({ color: 0x0b0f13, roughness: 0.8 });
  const whiteMat = new THREE.MeshStandardMaterial({ color: 0xe0e3d6, roughness: 0.55 });
  const glassMat = new THREE.MeshStandardMaterial({
    color: 0x1a3b4a,
    roughness: 0.15,
    metalness: 0.6,
  });
  const seatMat = new THREE.MeshStandardMaterial({ color: 0x1f264d, roughness: 0.9 });

  // Chassis & shell (front is -Z)
  addBox(busVisuals, 2.5, 0.65, 8.8, paintHex, 0, 1.05, 0, { material: busBodyMat, castShadow: true });
  addBox(busVisuals, 2.35, 0.12, 8.3, 0x0b0f13, 0, 1.4, 0, { material: darkMat });
  addBox(busVisuals, 2.55, 0.18, 8.85, 0xe0e3d6, 0, 3.0, 0, { material: whiteMat, castShadow: true });
  addBox(busVisuals, 2.5, 1.7, 0.16, paintHex, 0, 2.15, 4.3, { material: busBodyMat });
  addBox(busVisuals, 2.5, 0.75, 0.15, paintHex, 0, 1.5, -4.3, { material: busBodyMat });

  // Side windows & pillars (doorway gap left-front at side === -1, i >= 5)
  for (const side of [-1, 1]) {
    for (let i = 0; i < 8; i++) {
      const z = 3.6 - i * 1.05;
      if (side === -1 && i >= 5) continue;
      addBox(busVisuals, 0.06, 1.05, 0.91, 0x1a3b4a, side * 1.24, 2.25, z, { material: glassMat });
      addBox(busVisuals, 0.09, 1.5, 0.09, paintHex, side * 1.25, 2.18, z + 0.5, { material: busBodyMat });
    }
    addBox(busVisuals, 0.04, 0.17, 8.1, 0xe0e3d6, side * 1.26, 1.15, 0.1, { material: whiteMat });
  }

  // Seats & sleeper bunks for Konkan Sleeper (variant === 1)
  for (let row = 0; row < 6; row++) {
    for (const side of [-1, 1]) {
      const z = 3.1 - row * 0.87;
      const x = side * 0.72;
      addBox(busVisuals, 0.66, 0.22, 0.62, 0x1f264d, x, 1.68, z, { material: seatMat });
      addBox(busVisuals, 0.66, 0.7, 0.13, 0x1f264d, x, 2.02, z + 0.25, { material: seatMat });
      if (variant === 1 && row < 4) {
        addBox(busVisuals, 0.7, 0.12, 0.82, 0x1f264d, x, 2.58, z, { material: seatMat });
      }
    }
  }

  // Cockpit (right-hand drive: x = +0.65)
  addBox(busVisuals, 1.35, 0.38, 0.72, 0x0b0f13, 0.48, 1.91, -3.45, { material: darkMat });
  const steerGeo = new THREE.CylinderGeometry(0.24, 0.24, 0.05, 16);
  const steerMesh = new THREE.Mesh(steerGeo, darkMat);
  steerMesh.position.set(0.65, 2.1, -3.0);
  steerMesh.rotation.x = -0.7;
  busVisuals.add(steerMesh);
  addBox(busVisuals, 0.65, 0.2, 0.65, 0x1f264d, 0.65, 1.75, -2.22, { material: seatMat });

  // Hinged passenger door on left-front
  doorPivot = new THREE.Group();
  doorPivot.position.set(-1.27, 1.65, -3.55);
  busVisuals.add(doorPivot);
  addBox(doorPivot, 0.08, 1.55, 1.1, 0x1a3b4a, 0, 0.1, 0.55, { material: glassMat });

  // Lights
  busHeadlights = [];
  busBrakeMats = [];
  busIndicatorMats = [];
  const lampLensMat = new THREE.MeshStandardMaterial({
    color: 0xfff3c4,
    emissive: 0xffe49e,
    emissiveIntensity: 0.4,
  });

  for (let i = 0; i < 2; i++) {
    const x = i === 0 ? -0.85 : 0.85;
    addBox(busVisuals, 0.42, 0.2, 0.06, 0xfff3c4, x, 1.15, -4.4, { material: lampLensMat });

    const spot = new THREE.SpotLight(0xfff0c2, 0, 75, Math.PI / 5, 0.4, 1.1);
    spot.position.set(x, 1.3, -4.42);
    const target = new THREE.Object3D();
    target.position.set(x, 0.3, -24);
    busVisuals.add(target);
    spot.target = target;
    busVisuals.add(spot);
    busHeadlights.push(spot);

    const brakeMat = new THREE.MeshStandardMaterial({
      color: 0x2e0404,
      emissive: 0xff0000,
      emissiveIntensity: 0,
    });
    addBox(busVisuals, 0.3, 0.25, 0.06, 0x2e0404, x, 1.25, 4.41, { material: brakeMat });
    busBrakeMats.push(brakeMat);

    const fIndMat = new THREE.MeshStandardMaterial({
      color: 0x381a03,
      emissive: 0xff8004,
      emissiveIntensity: 0,
    });
    const rIndMat = new THREE.MeshStandardMaterial({
      color: 0x381a03,
      emissive: 0xff8004,
      emissiveIntensity: 0,
    });
    addBox(busVisuals, 0.18, 0.12, 0.06, 0x381a03, x, 1.55, -4.41, { material: fIndMat });
    addBox(busVisuals, 0.18, 0.12, 0.06, 0x381a03, x, 1.58, 4.41, { material: rIndMat });
    busIndicatorMats.push(
      { mat: fIndMat, left: i === 0 },
      { mat: rIndMat, left: i === 0 }
    );
  }

  // Yellow roof marker
  addBox(busVisuals, 1.3, 0.04, 1.6, 0xffd600, 0, 3.12, -1.9, {
    emissive: 0xffd600,
    emissiveIntensity: 0.7,
  });
}

function busDoorWorldPos() {
  const local = new THREE.Vector3(-2.2, 0, -2.4);
  local.applyAxisAngle(new THREE.Vector3(0, 1, 0), state.busYaw);
  return local.add(state.busPos);
}

// ---------------------------------------------------------------------------
// Core Simulation Helpers
// ---------------------------------------------------------------------------
function notify(text, duration = 4) {
  ui.toast.textContent = text;
  ui.toast.classList.remove('hidden');
  state.messageRemaining = duration;
}

function fine(amount, reason) {
  state.money = Math.max(0, state.money - amount);
  notify(`${reason}: -Rs ${Math.round(amount)}`);
}

function collisionPenalty(impact) {
  if (!state.playing || state.paused || impact < 2.2) return;
  state.satisfaction = Math.max(0, state.satisfaction - Math.min(15, Math.max(2, impact)));
  fine(Math.round(impact * 30), 'Collision');
}

function resetPassengers() {
  for (const p of pedestrians) {
    p.root.visible = true;
    p.root.position.copy(p.home);
    p.moving = false;
    p.hideOnArrival = false;
    p.leftLeg.rotation.x = 0;
    p.rightLeg.rotation.x = 0;
  }
}

function animateTransfer(stopIndex, boarding) {
  const doorPos = busDoorWorldPos();
  for (const p of pedestrians) {
    if (p.stopIndex !== stopIndex) continue;
    p.root.visible = true;
    p.moving = true;
    p.hideOnArrival = boarding;
    if (boarding) {
      p.target.copy(doorPos);
    } else {
      p.root.position.copy(doorPos);
      p.target.copy(p.home);
    }
  }
}

function resetVehicle(pos = SPAWN_POS, yaw = 0) {
  state.busPos.copy(pos);
  state.busYaw = yaw;
  state.busSpeed = 0;
  state.steering = 0;
  state.gear = 1;
  state.doorOpen = false;
  state.doorAngle = 0;
  state.previousZ = pos.z;
  state.lastPos.copy(pos);
  busGroup.position.copy(pos);
  busGroup.rotation.y = yaw;
}

function resetSession() {
  resetVehicle(SPAWN_POS, 0);
  state.satisfaction = 100;
  state.money = 2500;
  state.fuel = 100;
  state.passengers = 0;
  state.carrying = false;
  state.completed = false;
  state.serviceRemaining = 0;
  state.distanceMetres = 0;
  state.targetStop = 0;
  resetPassengers();
}

function startGame() {
  audio.ensure();
  configureBusVariant(state.selectedBus);
  resetSession();
  state.playing = true;
  state.paused = false;
  syncMenuUI();
  notify('Drive on the left. Follow the controls below.', 5);
}

function togglePause() {
  if (!state.playing) return;
  state.paused = !state.paused;
  syncMenuUI();
}

function northSouthGreen() {
  return (state.simTime % 32) < 18;
}

function speedLimitAt(pos) {
  return Math.abs(pos.z) > 130 ? 70 : 50;
}

function applyQuality() {
  const dpr = state.quality === 0 ? 1 : Math.min(window.devicePixelRatio || 1, state.quality === 2 ? 2 : 1.5);
  renderer.setPixelRatio(dpr);
  renderer.shadowMap.enabled = state.quality > 0;
  camera.far = state.quality === 0 ? 550 : 950;
  camera.updateProjectionMatrix();
  ui.graphicsBtn.textContent = `Graphics: ${QUALITY_NAMES[state.quality]}`;
}

function syncMenuUI() {
  ui.busName.textContent = BUS_NAMES[state.selectedBus];
  ui.modeName.textContent = MODE_NAMES[state.selectedMode];
  ui.weatherName.textContent = WEATHER_NAMES[state.selectedWeather];
  ui.autoToggle.checked = state.automatic;
  ui.volumeSlider.value = state.volume;
  ui.playBtn.textContent = state.paused ? '▶ Resume' : '▶ Play';
  ui.newSessionBtn.classList.toggle('hidden', !state.paused);

  const showMenu = !state.playing || state.paused;
  ui.menuOverlay.classList.toggle('hidden', !showMenu);
  ui.hud.classList.toggle('hidden', showMenu);
}

// ---------------------------------------------------------------------------
// Actions (keyboard + touch buttons share these)
// ---------------------------------------------------------------------------
function actionDoor() {
  if (!state.playing || state.paused) return;
  if (Math.abs(state.busSpeed) * 3.6 < 2) {
    state.doorOpen = !state.doorOpen;
  } else {
    notify('Stop fully before opening or closing the door.');
  }
}

function actionService() {
  if (!state.playing || state.paused || state.completed) return;
  if (state.selectedMode === 1 || state.selectedMode === 2 || state.selectedMode === 4) return;
  if (state.serviceRemaining > 0) return;

  const stop = stops[state.targetStop];
  const dist = state.busPos.distanceTo(stop.lane);
  if (dist > 13) {
    notify('Stop closer to the marked bus stop.');
    return;
  }
  if (Math.abs(state.busSpeed) * 3.6 > 1.2 || !state.doorOpen) {
    notify('Stop fully and open the passenger door with O.');
    return;
  }
  state.serviceRemaining = 4.0;
  animateTransfer(state.targetStop, !state.carrying);
  notify(state.carrying ? 'Passengers are leaving...' : 'Passengers are boarding...');
}

function actionReverse() {
  if (!state.playing || state.paused) return;
  if (Math.abs(state.busSpeed) * 3.6 < 2) {
    state.gear = state.gear < 0 ? 1 : -1;
  }
}

// ---------------------------------------------------------------------------
// Input Events
// ---------------------------------------------------------------------------
function setupInput() {
  window.addEventListener('keydown', (e) => {
    const code = e.code;
    if (['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Space'].includes(code)) {
      e.preventDefault();
    }
    audio.ensure();
    const firstPress = !keys.has(code);
    keys.add(code);

    if (!firstPress) return;

    if (code === 'Escape' && state.playing) {
      togglePause();
      return;
    }
    if (!state.playing || state.paused) return;

    if (code === 'KeyC') state.cockpit = !state.cockpit;
    if (code === 'KeyO') actionDoor();
    if (code === 'KeyF') actionService();
    if (code === 'KeyL') state.headlightOn = !state.headlightOn;
    if (code === 'KeyZ') state.indicator = state.indicator === -1 ? 0 : -1;
    if (code === 'KeyX') state.indicator = state.indicator === 1 ? 0 : 1;
    if (code === 'KeyR') actionReverse();
    if (code === 'Backspace') {
      e.preventDefault();
      resetVehicle(SPAWN_POS, 0);
      fine(100, 'Recovery assistance');
    }
    if (!state.automatic && (keys.has('ShiftLeft') || keys.has('ShiftRight'))) {
      if (code === 'KeyE') state.gear = Math.min(6, state.gear + 1);
      if (code === 'KeyQ') state.gear = Math.max(-1, state.gear - 1);
    }
  });

  window.addEventListener('keyup', (e) => {
    keys.delete(e.code);
  });

  window.addEventListener('blur', () => {
    keys.clear();
    touchKeys.clear();
    hornButtonHeld = false;
  });

  // Menu buttons
  ui.prevBus.onclick = () => {
    state.selectedBus = (state.selectedBus + 2) % 3;
    configureBusVariant(state.selectedBus);
    syncMenuUI();
  };
  ui.nextBus.onclick = () => {
    state.selectedBus = (state.selectedBus + 1) % 3;
    configureBusVariant(state.selectedBus);
    syncMenuUI();
  };
  ui.changeMode.onclick = () => {
    state.selectedMode = (state.selectedMode + 1) % MODE_NAMES.length;
    syncMenuUI();
  };
  ui.changeWeather.onclick = () => {
    state.selectedWeather = (state.selectedWeather + 1) % WEATHER_NAMES.length;
    syncMenuUI();
  };
  ui.autoToggle.onchange = () => {
    state.automatic = ui.autoToggle.checked;
  };
  ui.volumeSlider.oninput = () => {
    state.volume = parseFloat(ui.volumeSlider.value);
  };
  ui.graphicsBtn.onclick = () => {
    state.quality = (state.quality + 1) % 3;
    applyQuality();
  };
  ui.playBtn.onclick = () => {
    audio.ensure();
    if (state.paused) {
      state.paused = false;
      syncMenuUI();
    } else {
      startGame();
    }
  };
  ui.newSessionBtn.onclick = () => startGame();

  // Touch / quick action bar
  document.querySelectorAll('.touch-bar button').forEach((btn) => {
    const act = btn.dataset.action;
    if (act === 'horn') {
      btn.addEventListener('pointerdown', () => { audio.ensure(); hornButtonHeld = true; });
      btn.addEventListener('pointerup', () => { hornButtonHeld = false; });
      btn.addEventListener('pointerleave', () => { hornButtonHeld = false; });
      return;
    }
    btn.addEventListener('click', () => {
      audio.ensure();
      if (act === 'door') actionDoor();
      if (act === 'service') actionService();
      if (act === 'cam') state.cockpit = !state.cockpit;
      if (act === 'lights') state.headlightOn = !state.headlightOn;
      if (act === 'pause') togglePause();
    });
  });

  // Mobile driving pad
  const keyMap = { w: 'KeyW', s: 'KeyS', a: 'KeyA', d: 'KeyD' };
  document.querySelectorAll('#mobile-pad button').forEach((btn) => {
    const code = keyMap[btn.dataset.key];
    btn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      audio.ensure();
      touchKeys.add(code);
    });
    btn.addEventListener('pointerup', () => touchKeys.delete(code));
    btn.addEventListener('pointercancel', () => touchKeys.delete(code));
    btn.addEventListener('pointerleave', () => touchKeys.delete(code));
  });
}

// ---------------------------------------------------------------------------
// Update Loop
// ---------------------------------------------------------------------------
function updateLighting() {
  const daylight = Math.max(0, Math.min(1, Math.sin(((state.timeOfDay - 6) / 12) * Math.PI)));
  const weatherLight = state.selectedWeather === 0 ? 1.0 : 0.62;

  const sunAngle = ((state.timeOfDay - 6) * 15 * Math.PI) / 180;
  sunLight.position.set(Math.cos(sunAngle) * 180, Math.max(20, Math.sin(sunAngle) * 220), 110);
  sunLight.intensity = (0.08 + 1.65 * daylight) * weatherLight;
  sunLight.color.setRGB(
    THREE.MathUtils.lerp(0.5, 1.0, daylight),
    THREE.MathUtils.lerp(0.62, 0.95, daylight),
    THREE.MathUtils.lerp(0.95, 0.82, daylight)
  );

  hemiLight.intensity = (0.14 + 0.72 * daylight) * weatherLight;

  const sky = new THREE.Color(
    THREE.MathUtils.lerp(0.015, 0.43, daylight),
    THREE.MathUtils.lerp(0.025, 0.68, daylight),
    THREE.MathUtils.lerp(0.07, 0.86, daylight)
  );
  scene.background = sky;
  const fogDensity = state.selectedWeather === 3 ? 0.013 : state.selectedWeather === 2 ? 0.0045 : 0.0014;
  scene.fog.color.copy(sky);
  scene.fog.density = fogDensity;

  const night = daylight < 0.25;
  for (const m of streetLampMats) {
    m.emissiveIntensity = night ? 2.0 : 0;
  }

  rainSystem.visible = state.selectedWeather === 2;
}

function updateBus(dt) {
  const speedKph = Math.abs(state.busSpeed) * 3.6;
  const throttle = isDown('KeyW', 'ArrowUp') && state.fuel > 0 ? 1 : 0;
  const brake = isDown('KeyS', 'ArrowDown') ? 1 : 0;
  const handbrake = isDown('Space');
  const clutch = isDown('ShiftLeft', 'ShiftRight') ? 1 : 0;
  const steerInput = (isDown('KeyA', 'ArrowLeft') ? 1 : 0) - (isDown('KeyD', 'ArrowRight') ? 1 : 0);

  state.throttle = throttle;
  state.brake = brake;
  state.handbrake = handbrake;
  state.steering = THREE.MathUtils.lerp(state.steering, steerInput, Math.min(1, dt * 6));

  if (state.automatic && state.gear >= 0) {
    state.gear = Math.min(6, Math.max(1, 1 + Math.floor(speedKph / 18)));
  }

  const ratio = GEAR_RATIOS[String(state.gear)] ?? 0;
  const serviceBrake = state.doorOpen;
  const wetGrip = state.selectedWeather === 2 ? 0.78 : 1.0;

  if (!serviceBrake && state.gear !== 0 && state.fuel > 0 && clutch < 0.5) {
    const accel = Math.sign(ratio) * (4.2 + Math.abs(ratio) * 1.15) * throttle;
    state.busSpeed += accel * dt;
  }

  // Braking & drag
  const decel = (brake * 13 + (handbrake ? 18 : 0) + (serviceBrake ? 20 : 0)) * wetGrip;
  if (decel > 0) {
    if (Math.abs(state.busSpeed) <= decel * dt) state.busSpeed = 0;
    else state.busSpeed -= Math.sign(state.busSpeed) * decel * dt;
  } else {
    state.busSpeed *= Math.max(0, 1 - dt * (0.28 + Math.abs(state.busSpeed) * 0.015));
  }

  // Speed cap (max ~105 km/h forward, ~28 km/h reverse)
  state.busSpeed = THREE.MathUtils.clamp(state.busSpeed, -7.8, 29.2);

  // Steering (speed-sensitive arcade Ackermann)
  const steerFactor = THREE.MathUtils.clamp(state.busSpeed / 5.5, -1, 1);
  const maxTurn = THREE.MathUtils.lerp(1.15, 0.45, Math.min(1, speedKph / 90)) * wetGrip;
  state.busYaw += state.steering * maxTurn * steerFactor * dt;

  const fwd = new THREE.Vector3(-Math.sin(state.busYaw), 0, -Math.cos(state.busYaw));
  const nextPos = state.busPos.clone().addScaledVector(fwd, state.busSpeed * dt);

  // World bounds
  nextPos.x = THREE.MathUtils.clamp(nextPos.x, -420, 420);
  nextPos.z = THREE.MathUtils.clamp(nextPos.z, -420, 420);

  // Simple AABB collision against buildings
  const busR = 1.9;
  let collided = false;
  for (const b of buildingBoxes) {
    if (
      nextPos.x + busR > b.minX &&
      nextPos.x - busR < b.maxX &&
      nextPos.z + busR > b.minZ &&
      nextPos.z - busR < b.maxZ
    ) {
      collided = true;
      break;
    }
  }

  // Collision against AI traffic
  if (!collided) {
    for (const v of traffic) {
      const dx = nextPos.x - v.root.position.x;
      const dz = nextPos.z - v.root.position.z;
      const minDist = busR + Math.max(v.width, v.length * 0.45);
      if (dx * dx + dz * dz < minDist * minDist) {
        collided = true;
        break;
      }
    }
  }

  if (collided) {
    const impact = Math.abs(state.busSpeed);
    if (state.collisionCooldown <= 0 && impact > 2.2) {
      state.collisionCooldown = 2.0;
      collisionPenalty(impact);
    }
    state.busSpeed = -state.busSpeed * 0.25;
  } else {
    state.busPos.copy(nextPos);
  }

  state.collisionCooldown = Math.max(0, state.collisionCooldown - dt);
  state.rpm = THREE.MathUtils.clamp(650 + speedKph * Math.abs(ratio) * 21 + throttle * clutch * 1700, 650, 3000);
  state.fuel = Math.max(0, state.fuel - dt * (0.004 + throttle * 0.015));

  busGroup.position.copy(state.busPos);
  busGroup.rotation.y = state.busYaw;

  // Wheels animation
  const maxWheelAngle = 0.55;
  for (const w of busWheels) {
    if (w.isFront) w.pivot.rotation.y = state.steering * maxWheelAngle;
    w.spin.rotation.x -= (state.busSpeed * dt) / 0.48;
  }

  // Door swing animation
  const targetDoor = state.doorOpen ? -1.65 : 0;
  state.doorAngle = THREE.MathUtils.lerp(state.doorAngle, targetDoor, Math.min(1, dt * 5.5));
  if (doorPivot) doorPivot.rotation.y = state.doorAngle;

  // Lights
  for (const s of busHeadlights) s.intensity = state.headlightOn ? 18 : 0;
  const braking = brake > 0.1 || handbrake;
  for (const m of busBrakeMats) m.emissiveIntensity = braking ? 2.5 : 0;

  const blink = (state.simTime % 0.85) < 0.42;
  for (const ind of busIndicatorMats) {
    const lit = blink && ((ind.left && state.indicator === -1) || (!ind.left && state.indicator === 1));
    ind.mat.emissiveIntensity = lit ? 2.2 : 0;
  }
}

function updateTrafficAndSignals(dt) {
  const green = northSouthGreen();
  for (const m of signalLampMats) {
    m.color.setHex(green ? 0x00ff00 : 0xff0000);
    m.emissive.setHex(green ? 0x00ff00 : 0xff0000);
  }

  for (const v of traffic) {
    const sample = sampleLoop(v.distance);
    const pos = sample.pos;
    const fwd = sample.fwd;

    const approachingRed =
      !green &&
      Math.abs(pos.x) > 80 &&
      ((fwd.z < 0 && pos.z < 22 && pos.z > 8) || (fwd.z > 0 && pos.z > -22 && pos.z < -8));

    // Check if player bus is right ahead
    const toPlayer = state.busPos.clone().sub(pos);
    const distAhead = toPlayer.dot(fwd);
    const lateral = Math.abs(toPlayer.clone().addScaledVector(fwd, -distAhead).length());
    const blockedByPlayer = distAhead > 0 && distAhead < v.length * 0.5 + 11 && lateral < 3.5;

    if (!approachingRed && !blockedByPlayer) {
      v.distance += v.speed * dt;
    }

    const updated = sampleLoop(v.distance);
    v.root.position.copy(updated.pos);
    const targetYaw = Math.atan2(-updated.fwd.x, -updated.fwd.z);
    v.root.rotation.y = targetYaw;
  }
}

function updatePedestrians(dt) {
  for (const p of pedestrians) {
    if (!p.moving) continue;
    const delta = p.target.clone().sub(p.root.position);
    delta.y = 0;
    const len = delta.length();
    if (len < 0.2) {
      p.moving = false;
      p.leftLeg.rotation.x = 0;
      p.rightLeg.rotation.x = 0;
      if (p.hideOnArrival) p.root.visible = false;
      continue;
    }
    const step = Math.min(len, dt * 2.6);
    p.root.position.addScaledVector(delta.normalize(), step);
    p.root.rotation.y = Math.atan2(-delta.x, -delta.z);
    const swing = Math.sin(state.simTime * 12) * 0.45;
    p.leftLeg.rotation.x = swing;
    p.rightLeg.rotation.x = -swing;
  }
}

function updateMission(dt) {
  // Highlight active target stop
  stops.forEach((s, i) => {
    const isTarget =
      !state.completed &&
      (state.selectedMode === 0 || state.selectedMode === 3 || state.selectedMode === 5) &&
      i === state.targetStop;
    s.markerMat.emissiveIntensity = isTarget ? 1.3 + Math.sin(state.simTime * 5) * 0.4 : 0.25;
  });

  if (state.completed) return;
  const speedKph = Math.abs(state.busSpeed) * 3.6;

  // Red-light check
  const crossed =
    (state.previousZ > 0 && state.busPos.z <= 0) || (state.previousZ < 0 && state.busPos.z >= 0);
  if (crossed && Math.abs(Math.abs(state.busPos.x) - 86) < 8 && !northSouthGreen() && speedKph > 3) {
    fine(500, 'Red-light violation');
  }
  state.previousZ = state.busPos.z;

  if (state.selectedMode === 1) return; // Free Roam

  if (state.selectedMode === 2) {
    // Highway Distance
    if (state.distanceMetres >= 1500) {
      state.money += 1200;
      state.completed = true;
      notify('Distance contract complete: +Rs 1200', 8);
    }
    return;
  }

  if (state.selectedMode === 4) {
    // Parking Challenge
    const dist = state.busPos.distanceTo(PARKING_POS);
    const fwd = new THREE.Vector3(-Math.sin(state.busYaw), 0, -Math.cos(state.busYaw));
    const aligned = fwd.dot(new THREE.Vector3(0, 0, -1)) > 0.96;
    if (dist < 3.2 && speedKph < 1.2 && aligned) {
      state.money += 700;
      state.completed = true;
      notify('Parking complete: +Rs 700', 8);
    }
    return;
  }

  // Passenger service countdown
  if (state.serviceRemaining > 0) {
    if (speedKph > 1.2 || !state.doorOpen) {
      state.serviceRemaining = 0;
      notify('Service cancelled: stop and reopen the door.');
      return;
    }
    state.serviceRemaining -= dt;
    if (state.serviceRemaining <= 0) {
      if (!state.carrying) {
        state.passengers = state.selectedMode === 5 ? 12 : 8;
        state.carrying = true;
        const step = state.selectedMode === 5 ? 3 : 1;
        state.targetStop = (state.targetStop + step) % stops.length;
        notify('Boarding complete. Close the door and depart.');
      } else {
        const fare = Math.round(
          state.passengers * 35 * THREE.MathUtils.lerp(0.5, 1.2, state.satisfaction / 100)
        );
        state.money += fare;
        state.passengers = 0;
        state.carrying = false;
        if (state.selectedMode === 5) {
          state.completed = true;
          notify(`Transport contract complete! +Rs ${fare}`, 7);
        } else {
          state.targetStop = (state.targetStop + 1) % stops.length;
          state.satisfaction = Math.min(100, state.satisfaction + 4);
          notify(`Passengers delivered. Fare collected: +Rs ${fare}`);
        }
      }
    }
  }
}

function updateCamera(dt) {
  if (!state.playing) {
    // Showcase orbit around the selected bus on the main menu
    const angle = performance.now() * 0.00025;
    camera.position.set(
      state.busPos.x + Math.sin(angle) * 14,
      state.busPos.y + 4.8,
      state.busPos.z + Math.cos(angle) * 14
    );
    camera.lookAt(state.busPos.x - 2.0, state.busPos.y + 1.8, state.busPos.z);
    return;
  }

  if (state.cockpit) {
    const eyeLocal = new THREE.Vector3(0.65, 2.38, -2.65);
    eyeLocal.applyAxisAngle(new THREE.Vector3(0, 1, 0), state.busYaw).add(state.busPos);
    const lookLocal = new THREE.Vector3(0.65, 2.15, -24);
    lookLocal.applyAxisAngle(new THREE.Vector3(0, 1, 0), state.busYaw).add(state.busPos);
    camera.position.copy(eyeLocal);
    camera.lookAt(lookLocal);
  } else {
    const chaseLocal = new THREE.Vector3(0, 5.4, 13.5);
    chaseLocal.applyAxisAngle(new THREE.Vector3(0, 1, 0), state.busYaw).add(state.busPos);
    const blend = 1 - Math.exp(-6.5 * dt);
    camera.position.lerp(chaseLocal, blend);
    camera.lookAt(state.busPos.x, state.busPos.y + 1.9, state.busPos.z);
  }
}

function updateRain(dt) {
  if (!rainSystem.visible) return;
  rainSystem.position.set(state.busPos.x, 0, state.busPos.z);
  const attr = rainSystem.geometry.attributes.position;
  for (let i = 0; i < attr.count; i++) {
    let y = attr.getY(i) - 24 * dt;
    if (y < 0) y = 26;
    attr.setY(i, y);
  }
  attr.needsUpdate = true;
}

function objectiveText() {
  if (state.completed) return 'Objective complete. Continue driving or start a new session.';
  if (state.selectedMode === 1) return 'Explore freely. Traffic rules still apply.';
  if (state.selectedMode === 2) {
    return `Distance contract: ${(state.distanceMetres / 1000).toFixed(2)} / 1.50 km`;
  }
  if (state.selectedMode === 4) {
    return 'Park in the green bay near the south-east depot, facing north.';
  }
  const stop = stops[state.targetStop];
  const dist = Math.round(state.busPos.distanceTo(stop.lane));
  const svc = state.serviceRemaining > 0 ? ` • servicing ${state.serviceRemaining.toFixed(1)}s` : '';
  return `${state.carrying ? 'DROP OFF' : 'PICK UP'}: ${stop.name} • ${dist} m${svc}`;
}

function updateHUD() {
  ui.objective.textContent = objectiveText();
  ui.money.textContent = Math.round(state.money);
  ui.pax.textContent = state.passengers;
  ui.sat.textContent = Math.round(state.satisfaction);
  const hh = String(Math.floor(state.timeOfDay)).padStart(2, '0');
  const mm = String(Math.floor((state.timeOfDay % 1) * 60)).padStart(2, '0');
  ui.clock.textContent = `${hh}:${mm}`;

  ui.speed.textContent = String(Math.round(Math.abs(state.busSpeed) * 3.6)).padStart(3, '0');
  ui.gear.textContent = state.gear < 0 ? 'R' : state.gear === 0 ? 'N' : state.gear;
  ui.fuel.textContent = Math.round(state.fuel);
  ui.trans.textContent = state.automatic ? 'AUTO' : 'MANUAL';
  ui.door.textContent = state.doorOpen ? 'OPEN' : 'CLOSED';

  ui.indLights.classList.toggle('on', state.headlightOn);
  const blink = (state.simTime % 0.85) < 0.42;
  ui.indLeft.classList.toggle('blink', blink && state.indicator === -1);
  ui.indRight.classList.toggle('blink', blink && state.indicator === 1);

  const green = northSouthGreen();
  ui.indSignal.textContent = green ? 'N/S GREEN' : 'N/S RED';
  ui.indSignal.classList.toggle('sig-green', green);
  ui.indSignal.classList.toggle('sig-red', !green);

  if (state.messageRemaining > 0) {
    ui.toast.classList.remove('hidden');
  } else {
    ui.toast.classList.add('hidden');
  }

  drawMinimap();
}

function drawMinimap() {
  const ctx = ui.minimap.getContext('2d');
  const w = ui.minimap.width;
  const h = ui.minimap.height;
  const scale = w / 380;
  const toX = (wx) => w / 2 + wx * scale;
  const toY = (wz) => h / 2 + wz * scale; // North (-Z) is UP

  ctx.fillStyle = '#213324';
  ctx.fillRect(0, 0, w, h);

  // Roads
  ctx.fillStyle = '#333a40';
  const rw = 18 * scale;
  ctx.fillRect(toX(90) - rw / 2, toY(-169), rw, 338 * scale);
  ctx.fillRect(toX(-90) - rw / 2, toY(-169), rw, 338 * scale);
  ctx.fillRect(toX(-99), toY(-160) - rw / 2, 198 * scale, rw);
  ctx.fillRect(toX(-99), toY(160) - rw / 2, 198 * scale, rw);
  ctx.fillRect(toX(-99), toY(0) - rw / 2, 198 * scale, rw);
  ctx.fillRect(toX(0) - rw / 2, toY(-169), rw, 338 * scale);

  // Parking bay
  ctx.fillStyle = '#2ecc71';
  ctx.fillRect(toX(PARKING_POS.x) - 3, toY(PARKING_POS.z) - 5, 6, 10);

  // Bus stops
  stops.forEach((s, i) => {
    const isTarget =
      !state.completed &&
      (state.selectedMode === 0 || state.selectedMode === 3 || state.selectedMode === 5) &&
      i === state.targetStop;
    ctx.fillStyle = isTarget ? '#ff5722' : '#d9a441';
    ctx.beginPath();
    ctx.arc(toX(s.lane.x), toY(s.lane.z), isTarget ? 5.5 : 3.5, 0, Math.PI * 2);
    ctx.fill();
  });

  // AI Traffic dots
  ctx.fillStyle = '#9cd3ff';
  for (const v of traffic) {
    ctx.fillRect(toX(v.root.position.x) - 1.5, toY(v.root.position.z) - 1.5, 3, 3);
  }

  // Player bus arrow
  ctx.save();
  ctx.translate(toX(state.busPos.x), toY(state.busPos.z));
  ctx.rotate(-state.busYaw);
  ctx.fillStyle = '#ffd600';
  ctx.beginPath();
  ctx.moveTo(0, -7);
  ctx.lineTo(4.5, 5);
  ctx.lineTo(-4.5, 5);
  ctx.closePath();
  ctx.fill();
  ctx.restore();
}

// ---------------------------------------------------------------------------
// Main Animation Loop
// ---------------------------------------------------------------------------
let lastFrame = performance.now();

function animate(now) {
  requestAnimationFrame(animate);
  const dt = Math.min(0.05, Math.max(0.001, (now - lastFrame) / 1000));
  lastFrame = now;

  const simulating = state.playing && !state.paused;
  if (simulating) {
    state.simTime += dt;
    state.timeOfDay = (state.timeOfDay + dt / 90) % 24;
    state.messageRemaining = Math.max(0, state.messageRemaining - dt);

    updateBus(dt);
    state.distanceMetres += state.busPos.distanceTo(state.lastPos);
    state.lastPos.copy(state.busPos);

    if (Math.abs(state.busSpeed) * 3.6 > speedLimitAt(state.busPos)) {
      state.satisfaction = Math.max(0, state.satisfaction - dt * 0.22);
    }
    if (state.doorOpen && Math.abs(state.busSpeed) * 3.6 > 3) {
      state.satisfaction = Math.max(0, state.satisfaction - dt * 1.5);
    }

    updateTrafficAndSignals(dt);
    updatePedestrians(dt);
    updateMission(dt);
    updateRain(dt);
  }

  updateLighting();
  updateCamera(dt);

  audio.update({
    simulating,
    rpm: state.rpm,
    throttle: state.throttle,
    horn: isDown('KeyH') || hornButtonHeld,
    raining: state.selectedWeather === 2,
    volume: state.volume,
  });

  if (simulating) updateHUD();
  renderer.render(scene, camera);
}

// ---------------------------------------------------------------------------
// Bootstrap
// ---------------------------------------------------------------------------
function init() {
  try {
    renderer = new THREE.WebGLRenderer({ antialias: true });
    renderer.setSize(window.innerWidth, window.innerHeight);
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    ui.container.appendChild(renderer.domElement);

    scene = new THREE.Scene();
    scene.background = new THREE.Color(0x6eadcf);
    scene.fog = new THREE.FogExp2(0x6eadcf, 0.0014);

    camera = new THREE.PerspectiveCamera(65, window.innerWidth / window.innerHeight, 0.1, 950);

    sunLight = new THREE.DirectionalLight(0xfff2d1, 1.5);
    sunLight.castShadow = true;
    sunLight.shadow.mapSize.set(1024, 1024);
    sunLight.shadow.camera.near = 10;
    sunLight.shadow.camera.far = 550;
    sunLight.shadow.camera.left = -220;
    sunLight.shadow.camera.right = 220;
    sunLight.shadow.camera.top = 220;
    sunLight.shadow.camera.bottom = -220;
    scene.add(sunLight);

    hemiLight = new THREE.HemisphereLight(0xb8d9ff, 0x3b4d2b, 0.7);
    scene.add(hemiLight);

    buildWorld();
    buildBus();
    applyQuality();
    setupInput();
    syncMenuUI();
    updateLighting();

    window.addEventListener('resize', () => {
      camera.aspect = window.innerWidth / window.innerHeight;
      camera.updateProjectionMatrix();
      renderer.setSize(window.innerWidth, window.innerHeight);
    });

    requestAnimationFrame(animate);
  } catch (err) {
    ui.errorBanner.classList.remove('hidden');
    ui.errorMsg.textContent = `Error: ${err.message}`;
    console.error(err);
  }
}

init();
