import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';

/**
 * Stadia Hub — interactive 3D controller stage.
 *
 * Design constraints:
 *  - The GLB is authored by the Sculta build pipeline (`research/3d`).
 *  - Input mapping is name-based; missing nodes degrade gracefully so that
 *    lighting/rotation still work even if a model iteration renames a part.
 *  - Every control is wrapped in a local pivot so buttons, sticks and triggers
 *    can animate independently without touching the body mesh.
 *  - The stage never owns application state: the page calls `setInput(frame)`.
 */

const CONTROL_ALIASES = {
  a: ['Btn_A', 'Button_A', 'A_Button'],
  b: ['Btn_B', 'Button_B', 'B_Button'],
  x: ['Btn_X', 'Button_X', 'X_Button'],
  y: ['Btn_Y', 'Button_Y', 'Y_Button'],
  up: ['Dpad_Up', 'DPad_Up', 'DpadUp'],
  down: ['Dpad_Down', 'DPad_Down', 'DpadDown'],
  left: ['Dpad_Left', 'DPad_Left', 'DpadLeft'],
  right: ['Dpad_Right', 'DPad_Right', 'DpadRight'],
  lb: ['Btn_LB', 'Button_LB', 'LB'],
  rb: ['Btn_RB', 'Button_RB', 'RB'],
  back: ['Btn_Back', 'Button_Back', 'Options'],
  start: ['Btn_Start', 'Button_Start', 'Menu'],
  guide: ['Btn_Guide', 'Button_Guide', 'Stadia', 'StadiaButton'],
  capture: ['Btn_Capture', 'Button_Capture', 'Capture'],
  assistant: ['Btn_Assistant', 'Button_Assistant', 'Assistant'],
};

const STICK_ALIASES = { left: ['Stick_L', 'LeftStick', 'StickLeft'], right: ['Stick_R', 'RightStick', 'StickRight'] };
const TRIGGER_ALIASES = { left: ['Trigger_L', 'LeftTrigger'], right: ['Trigger_R', 'RightTrigger'] };

const ACCENTS = {
  a: new THREE.Color('#7dffb2'),
  b: new THREE.Color('#ff6f88'),
  x: new THREE.Color('#64b5ff'),
  y: new THREE.Color('#ffd36e'),
  up: new THREE.Color('#5cecff'),
  down: new THREE.Color('#5cecff'),
  left: new THREE.Color('#5cecff'),
  right: new THREE.Color('#5cecff'),
  lb: new THREE.Color('#9fb5ff'),
  rb: new THREE.Color('#9fb5ff'),
  back: new THREE.Color('#9fb5ff'),
  start: new THREE.Color('#9fb5ff'),
  guide: new THREE.Color('#ad9dff'),
  capture: new THREE.Color('#5cecff'),
  assistant: new THREE.Color('#ffb56b'),
};

const BUTTON_IDS = Object.keys(CONTROL_ALIASES);

export async function createControllerStage(container, options = {}) {
  const { modelUrl = '/models/stadia-controller.glb', accent = '#5cecff' } = options;
  if (!container) throw new Error('缺少 3D 容器');

  const canvasHost = document.createElement('div');
  canvasHost.className = 'stage-webgl-host';
  container.appendChild(canvasHost);

  let renderer;
  try {
    renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, powerPreference: 'high-performance' });
  } catch (error) {
    throw new Error('WebGL 初始化失败，无法显示 3D 手柄');
  }
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.setClearColor(0x000000, 0);
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.17;
  renderer.shadowMap.enabled = false;
  canvasHost.appendChild(renderer.domElement);
  renderer.domElement.style.display = 'block';
  renderer.domElement.style.width = '100%';
  renderer.domElement.style.height = '100%';
  renderer.domElement.setAttribute('aria-label', '可旋转的 Stadia 手柄 3D 模型');

  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(32, 1, 0.1, 80);
  camera.position.set(0, 0.24, 6.25);
  camera.lookAt(0, -0.07, 0);

  const controls = new OrbitControls(camera, renderer.domElement);
  controls.target.set(0, -0.07, 0);
  controls.enableDamping = true;
  controls.dampingFactor = 0.075;
  controls.enablePan = false;
  controls.enableZoom = true;
  controls.rotateSpeed = 0.7;
  controls.zoomSpeed = 0.7;
  controls.minDistance = 4.3;
  controls.maxDistance = 9;
  controls.minPolarAngle = Math.PI * 0.25;
  controls.maxPolarAngle = Math.PI * 0.72;
  controls.update();

  // Studio environment reflections are what make the PBR accents read as
  // "expensive" rather than flat plastic. Fall back to direct lights only.
  try {
    const pmrem = new THREE.PMREMGenerator(renderer);
    const envScene = new RoomEnvironment();
    const environment = pmrem.fromScene(envScene, 0.04).texture;
    scene.environment = environment;
    envScene.dispose?.();
    pmrem.dispose();
  } catch {
    /* Environment lighting is a visual nicety, not a requirement. */
  }

  const hemi = new THREE.HemisphereLight('#dcecff', '#0a0e1a', 1.25);
  scene.add(hemi);
  const key = new THREE.DirectionalLight('#fff5e8', 3.2);
  key.position.set(-3.4, 4.6, 5.2);
  scene.add(key);
  const rimCyan = new THREE.PointLight('#36d7ff', 48, 14, 2);
  rimCyan.position.set(-4.2, 0.2, 3.2);
  scene.add(rimCyan);
  const rimViolet = new THREE.PointLight('#8b6dff', 38, 14, 2);
  rimViolet.position.set(4.4, -1.3, 2.6);
  scene.add(rimViolet);
  const topWarm = new THREE.PointLight('#ff8d62', 24, 12, 2);
  topWarm.position.set(1.2, 3.8, 2.5);
  scene.add(topWarm);

  const stageRoot = new THREE.Group();
  scene.add(stageRoot);

  // Ambient halo rings behind the controller. They are subtle in 3D and
  // complement the CSS stage rings without competing with the model.
  const ringMat = new THREE.MeshBasicMaterial({
    color: new THREE.Color(accent),
    transparent: true,
    opacity: 0.17,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
    side: THREE.DoubleSide,
  });
  const halo = new THREE.Mesh(new THREE.RingGeometry(2.36, 2.375, 128), ringMat);
  halo.position.set(0, 0, -1.0);
  stageRoot.add(halo);
  const arcMat = ringMat.clone();
  arcMat.opacity = 0.21;
  const arc = new THREE.Mesh(new THREE.RingGeometry(2.72, 2.735, 128, 1, 0.45, 1.55), arcMat);
  arc.position.set(0, 0, -1.2);
  stageRoot.add(arc);

  // Sparse volumetric dust: gives the stage depth without a particle-heavy scene.
  const dustCount = 70;
  const dustPositions = new Float32Array(dustCount * 3);
  for (let i = 0; i < dustCount; i += 1) {
    const theta = Math.random() * Math.PI * 2;
    const radius = 2.2 + Math.random() * 2.6;
    dustPositions[i * 3] = Math.cos(theta) * radius;
    dustPositions[i * 3 + 1] = (Math.random() - 0.5) * 3.4;
    dustPositions[i * 3 + 2] = Math.sin(theta) * radius * 0.35 - 1.2;
  }
  const dustGeo = new THREE.BufferGeometry();
  dustGeo.setAttribute('position', new THREE.BufferAttribute(dustPositions, 3));
  const dustMat = new THREE.PointsMaterial({
    color: new THREE.Color('#88eaff'),
    size: 0.022,
    transparent: true,
    opacity: 0.48,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
    sizeAttenuation: true,
  });
  const dust = new THREE.Points(dustGeo, dustMat);
  scene.add(dust);

  let modelRoot = new THREE.Group();
  stageRoot.add(modelRoot);
  let loadedFromGlb = false;
  let wrappers = {};
  let materialsByButton = {};
  let target = {
    buttons: Object.fromEntries(BUTTON_IDS.map((id) => [id, 0])),
    axes: { leftX: 0, leftY: 0, rightX: 0, rightY: 0 },
    triggers: { left: 0, right: 0 },
  };
  const smooth = {
    buttons: Object.fromEntries(BUTTON_IDS.map((id) => [id, 0])),
    axes: { leftX: 0, leftY: 0, rightX: 0, rightY: 0 },
    triggers: { left: 0, right: 0 },
  };
  const baseTransforms = new Map();
  const tmpObject = new THREE.Object3D();
  let autoRotateResumeAt = 0;
  let userInteracted = false;
  let disposed = false;
  let visible = true;
  let resizeObserver = null;
  let firstFrameAt = performance.now();
  let canvasReady = false;

  function findByName(name) {
    for (const candidate of [name, name.toLowerCase()]) {
      const found = modelRoot.getObjectByName(candidate);
      if (found) return found;
    }
    // Fall back to a case-insensitive traversal.
    const wanted = name.toLowerCase();
    let match = null;
    modelRoot.traverse((obj) => {
      if (!match && obj.name?.toLowerCase() === wanted) match = obj;
    });
    return match;
  }

  function attachControl(object, id, type) {
    if (!object || !modelRoot) return null;
    modelRoot.updateMatrixWorld(true);
    object.updateWorldMatrix(true, true);
    const box = new THREE.Box3().setFromObject(object);
    if (box.isEmpty()) return null;
    const center = new THREE.Vector3();
    if (type === 'button') {
      // Buttons scale/press about their visual centre.
      box.getCenter(center);
    } else {
      // Sticks and triggers are authored with a real mechanical pivot (stick
      // base / trigger hinge). Preserve that pivot instead of re-centering
      // them, otherwise rotation would look detached from the shell.
      object.getWorldPosition(center);
    }
    const wrapper = new THREE.Group();
    wrapper.name = `Ctrl_${id}`;
    wrapper.position.copy(center);
    modelRoot.add(wrapper);
    wrapper.updateMatrixWorld(true);
    // `wrapper.attach` would preserve world transform, but wrapper is not an
    // ancestor yet in the desired transform; computed MatrixWorld of wrapper is
    // correct at this point. Reparent while preserving world:
    wrapper.attach(object);
    const entry = {
      id,
      type,
      object,
      wrapper,
      basePosition: wrapper.position.clone(),
      baseRotation: wrapper.rotation.clone(),
      baseScale: wrapper.scale.clone(),
      materials: [],
    };
    object.traverse((child) => {
      if (!child.isMesh) return;
      const mats = Array.isArray(child.material) ? child.material : [child.material];
      for (const mat of mats) {
        if (!mat) continue;
        const clone = mat.clone();
        if (Array.isArray(child.material)) {
          const idx = child.material.indexOf(mat);
          if (idx >= 0) child.material[idx] = clone;
        } else {
          child.material = clone;
        }
        const baseEmissive = clone.emissive ? clone.emissive.clone() : null;
        const baseIntensity = clone.emissiveIntensity ?? 1;
        entry.materials.push({ material: clone, baseEmissive, baseIntensity });
      }
    });
    wrappers[id] = entry;
    return entry;
  }

  function setupControls() {
    wrappers = {};
    materialsByButton = {};
    for (const id of BUTTON_IDS) {
      const candidates = CONTROL_ALIASES[id] || [];
      let object = null;
      for (const name of candidates) {
        object = findByName(name);
        if (object) break;
      }
      if (object) {
        const entry = attachControl(object, id, 'button');
        if (entry) materialsByButton[id] = entry.materials;
      }
    }
    for (const side of ['left', 'right']) {
      let stick = null;
      for (const name of STICK_ALIASES[side]) {
        stick = findByName(name);
        if (stick) break;
      }
      if (stick) attachControl(stick, `stick_${side}`, 'stick');
      let trigger = null;
      for (const name of TRIGGER_ALIASES[side]) {
        trigger = findByName(name);
        if (trigger) break;
      }
      if (trigger) attachControl(trigger, `trigger_${side}`, 'trigger');
    }
  }

  function normalizeAndOrient(root) {
    root.updateMatrixWorld(true);
    let box = new THREE.Box3().setFromObject(root);
    let size = box.getSize(new THREE.Vector3());
    // Sculta exports Y-up. If the model's thinnest axis is Y, it is lying flat
    // like a table; rotate it upright so its top face looks at the camera.
    if (size.y < size.z * 0.68 && size.x >= size.z * 0.72) {
      root.rotation.x = Math.PI / 2;
      root.updateMatrixWorld(true);
      box = new THREE.Box3().setFromObject(root);
      size = box.getSize(new THREE.Vector3());
    }
    const center = box.getCenter(new THREE.Vector3());
    const scale = 3.38 / Math.max(size.x, 0.001);
    root.scale.multiplyScalar(scale);
    root.updateMatrixWorld(true);
    box = new THREE.Box3().setFromObject(root);
    box.getCenter(center);
    root.position.sub(center);
    root.position.y += 0.02;
  }

  function makeFallbackModel() {
    const root = new THREE.Group();
    root.name = 'Stadia_Controller_Fallback';
    const shellMat = new THREE.MeshPhysicalMaterial({
      color: new THREE.Color('#171e2c'),
      roughness: 0.32,
      metalness: 0.35,
      clearcoat: 0.55,
      clearcoatRoughness: 0.28,
    });
    const gripMat = shellMat.clone();
    const darkMat = new THREE.MeshStandardMaterial({ color: '#0a0d15', roughness: 0.56, metalness: 0.2 });
    const body = new THREE.Mesh(new THREE.SphereGeometry(1, 56, 36), shellMat);
    body.scale.set(1.95, 0.72, 0.44);
    body.position.y = 0.22;
    root.add(body);
    const leftGrip = new THREE.Mesh(new THREE.CapsuleGeometry(0.38, 1.35, 10, 28), gripMat);
    leftGrip.position.set(-1.5, -0.7, 0.02);
    leftGrip.rotation.z = 0.34;
    root.add(leftGrip);
    const rightGrip = new THREE.Mesh(new THREE.CapsuleGeometry(0.38, 1.35, 10, 28), gripMat);
    rightGrip.position.set(1.5, -0.7, 0.02);
    rightGrip.rotation.z = -0.34;
    root.add(rightGrip);
    const addButton = (name, x, y, radius, mat, height = 0.1) => {
      const g = new THREE.Group();
      g.name = name;
      const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius * 0.95, height, 28), mat);
      mesh.rotation.x = Math.PI / 2;
      mesh.position.z = 0.44;
      g.add(mesh);
      g.position.set(x, y, 0);
      root.add(g);
      return g;
    };
    const addStick = (name, x, y) => {
      const g = new THREE.Group();
      g.name = name;
      const well = new THREE.Mesh(new THREE.CylinderGeometry(0.37, 0.37, 0.05, 32), darkMat);
      well.rotation.x = Math.PI / 2;
      well.position.z = 0.44;
      g.add(well);
      const stem = new THREE.Mesh(new THREE.CylinderGeometry(0.09, 0.12, 0.26, 20), darkMat);
      stem.rotation.x = Math.PI / 2;
      stem.position.z = 0.56;
      g.add(stem);
      const cap = new THREE.Mesh(new THREE.SphereGeometry(0.25, 28, 20), gripMat);
      cap.scale.z = 0.56;
      cap.position.z = 0.7;
      g.add(cap);
      g.position.set(x, y, 0);
      root.add(g);
      return g;
    };
    const btnMat = new THREE.MeshPhysicalMaterial({ color: '#1b2435', roughness: 0.34, metalness: 0.28, clearcoat: 0.5 });
    addButton('Btn_A', 1.46, 0.12, 0.16, btnMat);
    addButton('Btn_B', 1.78, 0.42, 0.16, btnMat);
    addButton('Btn_X', 1.14, 0.42, 0.16, btnMat);
    addButton('Btn_Y', 1.46, 0.72, 0.16, btnMat);
    addButton('Btn_Back', -0.42, 0.44, 0.075, darkMat, 0.08);
    addButton('Btn_Start', 0.42, 0.44, 0.075, darkMat, 0.08);
    addButton('Btn_Capture', -0.33, -0.12, 0.058, darkMat, 0.07);
    addButton('Btn_Assistant', 0.33, -0.12, 0.058, darkMat, 0.07);
    addButton('Btn_Guide', 0, 0.18, 0.16, new THREE.MeshPhysicalMaterial({ color: '#e8eef9', roughness: 0.25, metalness: 0.4, clearcoat: 0.8 }), 0.11);
    addButton('Btn_LB', -1.05, 0.94, 0.25, darkMat, 0.09).scale.y = 0.62;
    addButton('Btn_RB', 1.05, 0.94, 0.25, darkMat, 0.09).scale.y = 0.62;
    addButton('Btn_LT', -0.85, 1.06, 0.22, darkMat, 0.1).scale.y = 0.46;
    addButton('Btn_RT', 0.85, 1.06, 0.22, darkMat, 0.1).scale.y = 0.46;
    // Dpad: one group with independent directional caps.
    const dpad = new THREE.Group();
    dpad.name = 'Btn_Dpad';
    dpad.position.set(-1.28, 0.16, 0);
    const cross = new THREE.Mesh(new THREE.CylinderGeometry(0.33, 0.33, 0.05, 28), darkMat);
    cross.rotation.x = Math.PI / 2;
    cross.position.z = 0.44;
    dpad.add(cross);
    for (const [dir, dx, dy] of [['Up', 0, 0.23], ['Down', 0, -0.23], ['Left', -0.23, 0], ['Right', 0.23, 0]]) {
      const cap = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.11, 0.07, 20), btnMat);
      cap.rotation.x = Math.PI / 2;
      const g = new THREE.Group();
      g.name = `Dpad_${dir}`;
      cap.position.z = 0.47;
      g.position.set(dx, dy, 0);
      g.add(cap);
      dpad.add(g);
    }
    root.add(dpad);
    addStick('Stick_L', -0.62, 0.16);
    addStick('Stick_R', 0.62, 0.16);
    for (const [name, x] of [['Trigger_L', -0.62], ['Trigger_R', 0.62]]) {
      const g = new THREE.Group();
      g.name = name;
      const m = new THREE.Mesh(new THREE.CapsuleGeometry(0.18, 0.22, 6, 16), darkMat);
      m.position.set(x, 1.18, -0.05);
      m.rotation.z = Math.PI / 2;
      g.add(m);
      root.add(g);
    }
    return root;
  }

  function setInput(frame) {
    if (!frame) return;
    for (const id of BUTTON_IDS) target.buttons[id] = frame.buttons?.[id] ? 1 : 0;
    target.axes.leftX = Number(frame.axes?.leftX) || 0;
    target.axes.leftY = Number(frame.axes?.leftY) || 0;
    target.axes.rightX = Number(frame.axes?.rightX) || 0;
    target.axes.rightY = Number(frame.axes?.rightY) || 0;
    target.triggers.left = (Number(frame.triggers?.left) || 0) / 255;
    target.triggers.right = (Number(frame.triggers?.right) || 0) / 255;
  }

  function applyInputs(dt, elapsed) {
    const k = 1 - Math.exp(-Math.min(dt, 0.05) * 22);
    for (const id of BUTTON_IDS) {
      smooth.buttons[id] += (target.buttons[id] - smooth.buttons[id]) * k;
      const value = smooth.buttons[id];
      const entry = wrappers[id];
      if (!entry) continue;
      const s = 1 - value * 0.085;
      entry.wrapper.scale.copy(entry.baseScale).multiplyScalar(s);
      entry.wrapper.position.copy(entry.basePosition);
      // Pressing a button should read as a physical push into the shell, not
      // merely a colour change: move it slightly along the view depth.
      entry.wrapper.position.z -= value * 0.055;
      const accent = ACCENTS[id] || ACCENTS.a;
      for (const matInfo of entry.materials) {
        const mat = matInfo.material;
        if (mat.emissive) {
          if (matInfo.baseEmissive) mat.emissive.copy(matInfo.baseEmissive).lerp(accent, Math.min(1, value * 1.2));
          else mat.emissive.copy(accent);
          mat.emissiveIntensity = Math.max(mathBase(matInfo, mat), value * 1.75);
        }
      }
    }
    for (const side of ['left', 'right']) {
      const ax = target.axes[`${side}X`];
      const ay = target.axes[`${side}Y`];
      const keyX = `${side}X`;
      const keyY = `${side}Y`;
      smooth.axes[keyX] += (ax - smooth.axes[keyX]) * k;
      smooth.axes[keyY] += (ay - smooth.axes[keyY]) * k;
      const entry = wrappers[`stick_${side}`];
      if (entry) {
        entry.wrapper.rotation.copy(entry.baseRotation);
        entry.wrapper.rotation.x += -smooth.axes[keyY] * 0.26;
        entry.wrapper.rotation.y += smooth.axes[keyX] * 0.26;
      }
      const tKey = `${side}`;
      smooth.triggers[tKey] += (target.triggers[tKey] - smooth.triggers[tKey]) * k;
      const trigger = wrappers[`trigger_${side}`];
      if (trigger) {
        trigger.wrapper.rotation.copy(trigger.baseRotation);
        // Sculta's hinge authoring convention: negative local X rotation pulls
        // the lower trigger tip inward; max throw is ~17–20°.
        trigger.wrapper.rotation.x -= smooth.triggers[tKey] * 0.30;
      }
    }
  }

  function mathBase(matInfo, mat) {
    return Math.max(0, matInfo.baseIntensity ?? mat.emissiveIntensity ?? 0);
  }

  function animate() {
    if (disposed) return;
    const now = performance.now();
    const elapsed = (now - firstFrameAt) / 1000;
    const dt = Math.min(0.05, animate._last ? (now - animate._last) / 1000 : 0.016);
    animate._last = now;
    if (visible) {
      applyInputs(dt, elapsed);
      modelRoot.position.y = Math.sin(elapsed * 0.72) * 0.028;
      halo.rotation.z = elapsed * 0.035;
      arc.rotation.z = -elapsed * 0.055;
      dust.rotation.y = elapsed * 0.02;
      dust.position.y = Math.sin(elapsed * 0.3) * 0.04;
      // Gentle idle rotation while nobody is dragging; drag interrupt is sticky
      // for a few seconds so the user is never fighting the animation.
      if (!userInteracted) {
        controls.autoRotate = false;
      } else if (now > autoRotateResumeAt) {
        controls.autoRotate = true;
        controls.autoRotateSpeed = 0.35;
      }
      controls.update();
      renderer.render(scene, camera);
    }
  }

  controls.addEventListener('start', () => {
    userInteracted = true;
    controls.autoRotate = false;
  });
  controls.addEventListener('end', () => {
    autoRotateResumeAt = performance.now() + 7000;
  });

  function resize() {
    const rect = container.getBoundingClientRect();
    const width = Math.max(2, Math.round(rect.width));
    const height = Math.max(2, Math.round(rect.height));
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    // Keep the model comfortably framed on narrow or short containers.
    const fitDistance = width < 560 ? 6.9 : 6.25;
    if (!userInteracted) {
      camera.position.z = fitDistance;
      controls.update();
    }
    camera.updateProjectionMatrix();
  }
  resizeObserver = new ResizeObserver(() => resize());
  resizeObserver.observe(container);
  resize();

  function resetView() {
    userInteracted = false;
    controls.autoRotate = false;
    camera.position.set(0, 0.24, container.getBoundingClientRect().width < 560 ? 6.9 : 6.25);
    controls.target.set(0, -0.07, 0);
    controls.update();
  }

  // Load the Sculta-authored GLB. On any failure we fall back to a lightweight
  // procedural stand-in so the dashboard stays usable and the user is informed.
  const loader = new GLTFLoader();
  const loadPromise = new Promise((resolve) => {
    loader.load(
      modelUrl,
      (gltf) => {
        if (disposed) {
          disposeObject(gltf.scene);
          resolve(false);
          return;
        }
        loadedFromGlb = true;
        const root = gltf.scene;
        normalizeAndOrient(root);
        modelRoot.add(root);
        modelRoot.updateMatrixWorld(true);
        try {
          setupControls();
        } catch (error) {
          console.warn('[stage] control binding failed:', error);
        }
        resolve(true);
      },
      undefined,
      (error) => {
        console.warn('[stage] GLB unavailable, using fallback:', error?.message || error);
        if (!disposed) {
          const fallback = makeFallbackModel();
          modelRoot.add(fallback);
          modelRoot.updateMatrixWorld(true);
          setupControls();
        }
        resolve(false);
      }
    );
  });

  await loadPromise;
  canvasReady = true;
  firstFrameAt = performance.now();
  renderer.setAnimationLoop(animate);
  resize();

  function disposeObject(object) {
    object.traverse?.((node) => {
      node.geometry?.dispose?.();
      const mats = Array.isArray(node.material) ? node.material : node.material ? [node.material] : [];
      for (const mat of mats) {
        for (const key of Object.keys(mat)) {
          const value = mat[key];
          if (value?.isTexture) value.dispose?.();
        }
        mat.dispose?.();
      }
    });
  }

  return {
    isReady: () => canvasReady,
    loadedFromGlb: () => loadedFromGlb,
    setInput,
    resetView,
    dispose() {
      disposed = true;
      renderer.setAnimationLoop(null);
      resizeObserver?.disconnect();
      controls.dispose();
      disposeObject(scene);
      renderer.dispose();
      canvasHost.remove();
    },
  };
}
