// Reference numbers for the Unity physics port, computed with the browser app's own code
// (copied from garage-cycling-hero/src/src.html: helpers, noise, route, surfaces, curvature, VCAP, forces).
// Usage:  node Tools/physics_reference.js
// Prints the time to ride 1 km at a constant power from several start points on the Raging River loop.
// The Unity editor menu "Garage Cycling Hero > Check physics against browser" must agree within 1 %.
'use strict';
const fs = require('fs'), path = require('path');
const TRAIL = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'Assets', 'GarageCyclingHero', 'Resources', 'Trails', 'raging-river.json'), 'utf8'));

const TAU = Math.PI * 2;
const lerp = (a, b, t) => a + (b - a) * t;
const clamp = (x, a, b) => Math.max(a, Math.min(b, x));
function mulberry32(a){return function(){a|=0;a=a+0x6D2B79F5|0;let t=Math.imul(a^a>>>15,1|a);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296;};}
const rand = mulberry32(20261126);
const perm = new Uint8Array(512);
{ const p = [...Array(256).keys()]; for (let i = 255; i > 0; i--) { const j = Math.floor(rand() * (i + 1)); [p[i], p[j]] = [p[j], p[i]]; } for (let i = 0; i < 512; i++) perm[i] = p[i & 255]; }
const GX = [1,-1,1,-1,1,-1,0,0], GY = [1,1,-1,-1,0,0,1,-1];
function noise2(x, y){
  let X = Math.floor(x), Y = Math.floor(y); x -= X; y -= Y; X &= 255; Y &= 255;
  const u = x*x*x*(x*(x*6-15)+10), v = y*y*y*(y*(y*6-15)+10);
  const aa = perm[X+perm[Y]]&7, ab = perm[X+perm[Y+1]]&7, ba = perm[X+1+perm[Y]]&7, bb = perm[X+1+perm[Y+1]]&7;
  const n00 = GX[aa]*x + GY[aa]*y, n10 = GX[ba]*(x-1) + GY[ba]*y, n01 = GX[ab]*x + GY[ab]*(y-1), n11 = GX[bb]*(x-1) + GY[bb]*(y-1);
  return lerp(lerp(n00, n10, u), lerp(n01, n11, u), v);
}

const MTB = true;
const L = TRAIL.L, NT = TRAIL.NT, DS = L / NT;
const TX = new Float32Array(NT), TZ = new Float32Array(NT), TH = new Float32Array(NT), TG = new Float32Array(NT), TDX = new Float32Array(NT), TDZ = new Float32Array(NT);
for (let k = 0; k < NT; k++){ TX[k] = TRAIL.x[k]; TZ[k] = TRAIL.z[k]; TH[k] = TRAIL.h[k]; }
for (let k = 0; k < NT; k++){ const a = (k+NT-1)%NT, b = (k+1)%NT; TG[k] = (TH[b] - TH[a])/(2*DS); }
for (let k = 0; k < NT; k++){ const a = (k+NT-1)%NT, b = (k+1)%NT; let dx = TX[b]-TX[a], dz = TZ[b]-TZ[a]; const n = Math.hypot(dx, dz); TDX[k] = dx/n; TDZ[k] = dz/n; }
const wrapS = s => ((s % L) + L) % L;
function arrAt(A, s){ const f = wrapS(s)/DS, i = Math.floor(f) % NT, t = f - Math.floor(f); return lerp(A[i], A[(i+1) % NT], t); }
const gS = s => arrAt(TG, s);
const ROAD_END = (() => { let hi = 0; for (let k = 0; k < NT; k++) if (TH[k] > TH[hi]) hi = k; return hi*DS; })();
const onFR = s => { s = wrapS(s); return s <= ROAD_END + 40 || s >= L - 560; };
const TRUF = new Float32Array(NT), TCRR = new Float32Array(NT), TGRIP = new Float32Array(NT);
for (let k = 0; k < NT; k++){
  const s = k*DS;
  if (onFR(s)){ const r = 0.4 + 0.25*clamp(0.5 + noise2(s/45, 5.1) + 0.3*noise2(s/11, 1.7), 0, 1); TRUF[k] = r; TCRR[k] = 0.0125 + 0.004*(r - 0.4); TGRIP[k] = 0.55; }
  else { const r = 0.55 + 0.5*clamp(0.5 + noise2(s/55, 7.7) + 0.35*noise2(s/13, 2.1), 0, 1) + 0.25*clamp(Math.abs(TG[k])*4, 0, 1); TRUF[k] = r; TCRR[k] = 0.016 + 0.010*r; TGRIP[k] = 0.6 - 0.12*(r - 0.55); }
}
const surfAt = s => { const k = Math.floor(wrapS(s)/DS) % NT; return { crr: TCRR[k], rough: TRUF[k], grip: TGRIP[k] }; };
const KAP = new Float32Array(NT);
{ const raw = new Float32Array(NT), hw = Math.max(2, Math.round(8/DS));
  for (let k = 0; k < NT; k++){ const a = (k+NT-2)%NT, b = (k+2)%NT; let dh = Math.atan2(TDX[b], TDZ[b]) - Math.atan2(TDX[a], TDZ[a]); if (dh > Math.PI) dh -= TAU; if (dh < -Math.PI) dh += TAU; raw[k] = dh/(4*DS); }
  for (let k = 0; k < NT; k++){ let sum = 0, w = 0; for (let j = -hw; j <= hw; j++){ const ww = 1 - Math.abs(j)/(hw + 1); sum += raw[(k + j + NT) % NT]*ww; w += ww; } KAP[k] = sum/w; } }
const VCAP = new Float32Array(NT), BRAKE = 2.6;
for (let k = 0; k < NT; k++) VCAP[k] = Math.min(10.5, Math.sqrt(TGRIP[k]*9.81/Math.max(1e-4, Math.abs(KAP[k]))));
for (let pass = 0; pass < 2; pass++) for (let k = NT-1; k >= 0; k--){ const nx = VCAP[(k+1)%NT]; VCAP[k] = Math.min(VCAP[k], Math.sqrt(nx*nx + 2*BRAKE*DS)); }

function rideConstantPower(watts, s0, meters, dt = 1/60){
  const riderKg = 80, bikeKg = 16.3, CdA = 0.55*Math.pow(riderKg/75, 0.425), rotKg = 2.2, eta = 0.975, rho = 1.2;
  let s = s0, v = 3.0, t = 0, d = 0;
  while (d < meters && t < 7200){
    const grade = gS(s), Crr = surfAt(s).crr;
    const m = riderKg + bikeKg, g = 9.81, th = Math.atan(grade);
    const Fg = m*g*Math.sin(th), Frr = Crr*m*g*Math.cos(th)*(v > 0.05 ? 1 : 0), Fa = 0.5*rho*CdA*v*v;
    const Fp = Math.min(watts*eta/Math.max(v, 0.5), 0.6*m*g);
    const acc = (Fp - Fg - Frr - Fa) / (m + rotKg);
    v = clamp(v + acc*dt, 0, 27);
    { const cap = arrAt(VCAP, s); if (v > cap + 0.05) v = Math.max(cap, v - (BRAKE + 1.5)*dt); }
    s = (s + v*dt) % L; d += v*dt; t += dt;
  }
  return t;
}

const cases = [[200, 1], [250, 2000], [150, 4000], [220, 6000], [180, 8500]];
console.log('summit_m', ROAD_END.toFixed(1), 'climb_ft', ((TH[Math.round(ROAD_END/DS)] - TH[0])*3.28084).toFixed(0));
for (const [w, s0] of cases) console.log(`case ${w} ${s0} ${rideConstantPower(w, s0, 1000).toFixed(3)}`);
