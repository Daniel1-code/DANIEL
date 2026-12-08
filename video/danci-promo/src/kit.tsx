import React from 'react';
import {
  AbsoluteFill,
  Easing,
  Img,
  interpolate,
  OffthreadVideo,
  random,
  Sequence,
  staticFile,
  useCurrentFrame,
} from 'remotion';

export const FPS = 30;
export const f = (s: number) => Math.round(s * FPS);
export const ease = Easing.bezier(0.22, 1, 0.36, 1);
export const easeInOut = Easing.bezier(0.65, 0, 0.35, 1);
export const ip = (
  x: number,
  a: [number, number],
  b: [number, number],
  e: (t: number) => number = ease,
) => interpolate(x, a, b, {extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: e});

export const C = {
  bg: '#040916',
  cyan: '#2EE6F5',
  teal: '#14B8A6',
  violet: '#8B5CF6',
  pink: '#EC4899',
  amber: '#F5B544',
  green: '#34D399',
  red: '#F43F5E',
  text: '#EEF4FF',
  muted: '#93A4C8',
};
export const FONT = "'Inter', 'Inter Display', system-ui, sans-serif";
export const GRAD = `linear-gradient(90deg, ${C.cyan}, ${C.violet} 55%, ${C.pink})`;

/** Local-time helper: seconds since the start of the current Sequence. */
export const useT = () => useCurrentFrame() / FPS;

/* ------------------------------------------------------------------ */
/* Background                                                          */
/* ------------------------------------------------------------------ */
export const Background: React.FC<{tint?: number}> = ({tint = 0}) => {
  const fr = useCurrentFrame();
  const t = fr / FPS;
  const b1x = 30 + 12 * Math.sin(t * 0.13);
  const b1y = 30 + 10 * Math.cos(t * 0.11);
  const b2x = 72 + 10 * Math.cos(t * 0.09);
  const b2y = 70 + 12 * Math.sin(t * 0.12);
  return (
    <AbsoluteFill style={{background: C.bg, overflow: 'hidden'}}>
      <AbsoluteFill
        style={{
          background: `radial-gradient(900px 700px at ${b1x}% ${b1y}%, rgba(46,230,245,${0.16 - tint * 0.1}), transparent 70%),
             radial-gradient(1000px 800px at ${b2x}% ${b2y}%, rgba(139,92,246,${0.2 - tint * 0.1}), transparent 70%),
             radial-gradient(700px 500px at 50% 110%, rgba(${tint > 0 ? '244,63,94' : '236,72,153'},${0.1 + tint * 0.18}), transparent 70%)`,
        }}
      />
      {/* perspective grid floor */}
      <div
        style={{
          position: 'absolute',
          left: -960,
          right: -960,
          top: 560,
          height: 1400,
          transform: 'perspective(900px) rotateX(72deg)',
          transformOrigin: '50% 0%',
          backgroundImage: `linear-gradient(rgba(46,230,245,0.16) 1px, transparent 1px), linear-gradient(90deg, rgba(46,230,245,0.16) 1px, transparent 1px)`,
          backgroundSize: '80px 80px',
          backgroundPosition: `0px ${(fr * 0.8) % 80}px`,
          maskImage: 'linear-gradient(to bottom, rgba(0,0,0,0.9), transparent 70%)',
          WebkitMaskImage: 'linear-gradient(to bottom, rgba(0,0,0,0.9), transparent 70%)',
          opacity: 0.55,
        }}
      />
      {/* particles */}
      {new Array(46).fill(0).map((_, i) => {
        const x = random('x' + i) * 1920;
        const sp = 8 + random('s' + i) * 22;
        const y = 1120 - ((random('y' + i) * 1200 + t * sp) % 1200);
        const s = 1 + random('r' + i) * 2.4;
        const o = 0.15 + random('o' + i) * 0.45;
        return (
          <div
            key={i}
            style={{
              position: 'absolute',
              left: x + 20 * Math.sin(t * 0.5 + i),
              top: y,
              width: s,
              height: s,
              borderRadius: 9,
              background: i % 3 === 0 ? C.violet : C.cyan,
              opacity: o,
              boxShadow: `0 0 ${s * 4}px ${i % 3 === 0 ? C.violet : C.cyan}`,
            }}
          />
        );
      })}
      <AbsoluteFill
        style={{background: 'radial-gradient(ellipse at center, transparent 55%, rgba(0,0,0,0.65) 100%)'}}
      />
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* Logo                                                                */
/* ------------------------------------------------------------------ */
export const Logo: React.FC<{size: number; draw?: number; glow?: number}> = ({size, draw = 1, glow = 1}) => {
  const per = 6 * 46;
  return (
    <svg width={size} height={size} viewBox="0 0 120 120" style={{overflow: 'visible'}}>
      <defs>
        <linearGradient id="lg" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor={C.cyan} />
          <stop offset="0.55" stopColor={C.violet} />
          <stop offset="1" stopColor={C.pink} />
        </linearGradient>
        <filter id="gl">
          <feGaussianBlur stdDeviation={3 * glow} result="b" />
          <feMerge>
            <feMergeNode in="b" />
            <feMergeNode in="SourceGraphic" />
          </feMerge>
        </filter>
      </defs>
      <polygon
        points="60,14 100,37 100,83 60,106 20,83 20,37"
        fill="rgba(20,30,70,0.85)"
        stroke="url(#lg)"
        strokeWidth={6}
        strokeLinejoin="round"
        strokeDasharray={per}
        strokeDashoffset={per * (1 - draw)}
        filter="url(#gl)"
        fillOpacity={draw}
      />
      <g opacity={ip(draw, [0.6, 1], [0, 1])} transform={`translate(0 ${ip(draw, [0.6, 1], [8, 0])})`}>
        <polygon points="60,50 80,60 60,70 40,60" fill="#3FE0D0" />
        <polygon points="40,60 60,70 60,78 40,68" fill="#169C95" />
        <polygon points="80,60 60,70 60,78 80,68" fill="#0E7C78" />
      </g>
    </svg>
  );
};

export const Wordmark: React.FC<{size: number}> = ({size}) => (
  <span style={{fontFamily: FONT, fontWeight: 300, fontSize: size, color: C.text, letterSpacing: -size * 0.02}}>
    Dan
    <span style={{fontWeight: 800, background: GRAD, WebkitBackgroundClip: 'text', color: 'transparent'}}>CI</span>
  </span>
);

/* ------------------------------------------------------------------ */
/* Kinetic text                                                        */
/* ------------------------------------------------------------------ */
export const Words: React.FC<{
  text: string;
  at: number; // seconds (local)
  size?: number;
  weight?: number;
  color?: string;
  grad?: boolean;
  stagger?: number;
  style?: React.CSSProperties;
  out?: number;
}> = ({text, at, size = 64, weight = 700, color = C.text, grad, stagger = 0.06, style, out}) => {
  const t = useT();
  const words = text.split(' ');
  const o = out !== undefined ? ip(t, [out, out + 0.4], [1, 0]) : 1;
  return (
    <div style={{fontFamily: FONT, fontSize: size, fontWeight: weight, lineHeight: 1.12, letterSpacing: -size * 0.025, opacity: o, ...style}}>
      {words.map((w, i) => {
        const p = ip(t, [at + i * stagger, at + i * stagger + 0.55], [0, 1]);
        return (
          <span
            key={i}
            style={{
              display: 'inline-block',
              marginRight: size * 0.26,
              opacity: p,
              transform: `translateY(${(1 - p) * size * 0.55}px)`,
              filter: `blur(${(1 - p) * 8}px)`,
              ...(grad
                ? {background: GRAD, WebkitBackgroundClip: 'text', color: 'transparent', paddingBottom: size * 0.08}
                : {color}),
            }}
          >
            {w}
          </span>
        );
      })}
    </div>
  );
};

export const Chip: React.FC<{
  at: number;
  children: React.ReactNode;
  color?: string;
  style?: React.CSSProperties;
  size?: number;
}> = ({at, children, color = C.cyan, style, size = 26}) => {
  const t = useT();
  const p = ip(t, [at, at + 0.5], [0, 1]);
  return (
    <div
      style={{
        position: 'absolute',
        fontFamily: FONT,
        fontSize: size,
        fontWeight: 600,
        color: C.text,
        padding: `${size * 0.5}px ${size * 0.9}px`,
        borderRadius: 999,
        background: 'rgba(10,18,40,0.82)',
        border: `1.5px solid ${color}`,
        boxShadow: `0 0 28px ${color}55, inset 0 0 18px ${color}22`,
        opacity: p,
        transform: `scale(${0.7 + 0.3 * p}) translateY(${(1 - p) * 20}px)`,
        whiteSpace: 'nowrap',
        display: 'flex',
        alignItems: 'center',
        gap: size * 0.45,
        ...style,
      }}
    >
      <span style={{width: size * 0.36, height: size * 0.36, borderRadius: 99, background: color, boxShadow: `0 0 12px ${color}`}} />
      {children}
    </div>
  );
};

/* ------------------------------------------------------------------ */
/* App view: crops the Revit/DanCI capture and zooms into regions.     */
/* ------------------------------------------------------------------ */
export type Clip = {at: number; from?: number; rate?: number; still?: string};
export type Focus = {at: number; cx: number; cy: number; z: number};
export type Callout = {at: number; until?: number; x: number; y: number; w: number; h: number; label?: string; color?: string; side?: 'top' | 'bottom'};

const CROP = {x: 95, y: 0, w: 1730, h: 1030};

const lerpFocus = (keys: Focus[], t: number) => {
  if (!keys.length) return {cx: CROP.x + CROP.w / 2, cy: CROP.y + CROP.h / 2, z: 1};
  if (t <= keys[0].at) return keys[0];
  for (let i = 0; i < keys.length - 1; i++) {
    const a = keys[i];
    const b = keys[i + 1];
    const dur = Math.min(1.1, b.at - a.at);
    const s = b.at - dur;
    if (t < s) return a;
    if (t < b.at) {
      const p = easeInOut((t - s) / dur);
      return {cx: a.cx + (b.cx - a.cx) * p, cy: a.cy + (b.cy - a.cy) * p, z: a.z + (b.z - a.z) * p, at: t};
    }
  }
  return keys[keys.length - 1];
};

export const FULL = {at: 0, cx: CROP.x + CROP.w / 2, cy: CROP.y + CROP.h / 2, z: 1};

export const AppView: React.FC<{
  W: number;
  clips: Clip[];
  focus?: Focus[];
  callouts?: Callout[];
  sceneEnd: number; // seconds local
  drift?: boolean;
}> = ({W, clips, focus = [], callouts = [], sceneEnd, drift = true}) => {
  const t = useT();
  const H = (W * CROP.h) / CROP.w;
  const k = W / CROP.w;
  const fo = lerpFocus(focus.length ? focus : [FULL], t);
  const z = fo.z * (drift ? 1 + 0.012 * t / 10 : 1);
  const tx = (x: number) => W / 2 + (x - fo.cx) * k * z;
  const ty = (y: number) => H / 2 + (y - fo.cy) * k * z;
  return (
    <div style={{position: 'relative', width: W, height: H, overflow: 'hidden', background: '#0A1022'}}>
      <div
        style={{
          position: 'absolute',
          left: 0,
          top: 0,
          width: 1920,
          height: 1080,
          transformOrigin: '0 0',
          transform: `translate(${W / 2}px, ${H / 2}px) scale(${k * z}) translate(${-fo.cx}px, ${-fo.cy}px)`,
        }}
      >
        {clips.map((c, i) => {
          const next = clips[i + 1]?.at ?? sceneEnd + 1;
          const from = f(c.at);
          const dur = Math.max(1, f(next) - from + 10);
          return (
            <Sequence key={i} from={from} durationInFrames={dur} layout="none">
              <ClipLayer c={c} fade={i > 0} />
            </Sequence>
          );
        })}
        {callouts.map((c, i) => {
          const p = ip(t, [c.at, c.at + 0.5], [0, 1]);
          const q = c.until !== undefined ? ip(t, [c.until, c.until + 0.35], [1, 0]) : 1;
          const col = c.color ?? C.cyan;
          const per = 2 * (c.w + c.h);
          return (
            <svg
              key={i}
              style={{position: 'absolute', left: c.x - 6, top: c.y - 6, overflow: 'visible', opacity: q}}
              width={c.w + 12}
              height={c.h + 12}
            >
              <rect
                x={0}
                y={0}
                width={c.w + 12}
                height={c.h + 12}
                rx={10}
                fill={`${col}14`}
                fillOpacity={p}
                stroke={col}
                strokeWidth={3 / (k * z) * 1.4}
                strokeDasharray={per}
                strokeDashoffset={per * (1 - p)}
                style={{filter: `drop-shadow(0 0 ${6 / (k * z)}px ${col})`}}
              />
            </svg>
          );
        })}
      </div>
      {/* labels in screen space */}
      {callouts
        .filter((c) => c.label)
        .map((c, i) => {
          const p = ip(t, [c.at + 0.2, c.at + 0.7], [0, 1]);
          const q = c.until !== undefined ? ip(t, [c.until, c.until + 0.35], [1, 0]) : 1;
          const col = c.color ?? C.cyan;
          const below = c.side === 'bottom';
          const x = tx(c.x + c.w / 2);
          const y = below ? ty(c.y + c.h) + 22 : ty(c.y) - 22;
          return (
            <div
              key={'l' + i}
              style={{
                position: 'absolute',
                left: x,
                top: y,
                transform: `translate(-50%, ${below ? 0 : -100}%) translateY(${(1 - p) * (below ? -14 : 14)}px)`,
                opacity: p * q,
                fontFamily: FONT,
                fontWeight: 700,
                fontSize: 24,
                color: '#061020',
                background: col,
                padding: '9px 18px',
                borderRadius: 10,
                boxShadow: `0 8px 30px ${col}66`,
                whiteSpace: 'nowrap',
              }}
            >
              {c.label}
            </div>
          );
        })}
    </div>
  );
};

const ClipLayer: React.FC<{c: Clip; fade: boolean}> = ({c, fade}) => {
  const fr = useCurrentFrame();
  const o = fade ? ip(fr, [0, 10], [0, 1]) : 1;
  const st: React.CSSProperties = {position: 'absolute', left: 0, top: 0, width: 1920, height: 1080, opacity: o};
  if (c.still) return <Img src={staticFile(c.still)} style={st} />;
  return (
    <div style={st}>
      <OffthreadVideo
        src={staticFile('demo.mp4')}
        trimBefore={f(c.from ?? 0)}
        playbackRate={c.rate ?? 1}
        muted
        style={{width: 1920, height: 1080}}
      />
    </div>
  );
};

/* Glassy device frame with a gentle 3D float. */
export const Device: React.FC<{
  children: React.ReactNode;
  x: number;
  y: number;
  rotY?: number;
  rotX?: number;
  inAt?: number;
  outAt?: number;
  style?: React.CSSProperties;
}> = ({children, x, y, rotY = 0, rotX = 0, inAt = 0, outAt, style}) => {
  const t = useT();
  const p = ip(t, [inAt, inAt + 0.9], [0, 1]);
  const q = outAt !== undefined ? ip(t, [outAt, outAt + 0.5], [1, 0]) : 1;
  const fy = Math.sin(t * 0.8) * 6;
  const sheen = ((t - inAt) * 0.35) % 2.2;
  return (
    <div style={{position: 'absolute', left: x, top: y, perspective: 2400, opacity: p * q, ...style}}>
      <div
        style={{
          transform: `translateY(${fy + (1 - p) * 60}px) rotateY(${rotY + (1 - p) * rotY * 0.8}deg) rotateX(${rotX + (1 - p) * 10}deg) scale(${0.92 + 0.08 * p})`,
          borderRadius: 18,
          overflow: 'hidden',
          border: '1.5px solid rgba(160,200,255,0.22)',
          boxShadow: `0 40px 120px rgba(0,0,0,0.6), 0 0 80px rgba(46,230,245,0.14)`,
          position: 'relative',
          filter: `blur(${(1 - q) * 6}px)`,
        }}
      >
        {children}
        <div
          style={{
            position: 'absolute',
            inset: 0,
            pointerEvents: 'none',
            background: `linear-gradient(115deg, transparent ${(sheen - 0.3) * 100}%, rgba(255,255,255,0.07) ${sheen * 100}%, transparent ${(sheen + 0.25) * 100}%)`,
          }}
        />
      </div>
    </div>
  );
};

/* Fade the whole scene in and out. */
export const SceneFade: React.FC<{dur: number; children: React.ReactNode}> = ({dur, children}) => {
  const t = useT();
  const o = Math.min(ip(t, [0, 0.45], [0, 1]), ip(t, [dur - 0.45, dur], [1, 0]));
  const s = ip(t, [0, 0.6], [1.03, 1]);
  return <AbsoluteFill style={{opacity: o, transform: `scale(${s})`}}>{children}</AbsoluteFill>;
};

/* A vertical list of tabs that highlights in sync with the voice. */
export const TabRail: React.FC<{
  title: string;
  num: string;
  items: {label: string; at: number}[];
  x: number;
  y: number;
  color?: string;
}> = ({title, num, items, x, y, color = C.cyan}) => {
  const t = useT();
  let active = -1;
  items.forEach((it, i) => {
    if (t >= it.at) active = i;
  });
  return (
    <div style={{position: 'absolute', left: x, top: y, fontFamily: FONT, width: 460}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 14, opacity: ip(t, [0.1, 0.6], [0, 1])}}>
        <div
          style={{
            width: 44,
            height: 44,
            borderRadius: 99,
            border: `2px solid ${color}`,
            color,
            fontWeight: 800,
            fontSize: 20,
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
          }}
        >
          {num}
        </div>
        <div style={{color, fontWeight: 800, fontSize: 24, letterSpacing: 4}}>{title}</div>
      </div>
      <div style={{marginTop: 26, display: 'flex', flexDirection: 'column', gap: 14}}>
        {items.map((it, i) => {
          const p = ip(t, [0.3 + i * 0.12, 0.8 + i * 0.12], [0, 1]);
          const on = i === active;
          const done = i < active;
          const hp = on ? ip(t, [it.at, it.at + 0.35], [0, 1]) : 0;
          return (
            <div
              key={i}
              style={{
                opacity: p,
                transform: `translateX(${(1 - p) * -40 + hp * 14}px)`,
                display: 'flex',
                alignItems: 'center',
                gap: 16,
                padding: '16px 22px',
                borderRadius: 14,
                background: on ? `linear-gradient(90deg, ${color}33, ${color}08)` : 'rgba(255,255,255,0.03)',
                border: `1.5px solid ${on ? color : 'rgba(255,255,255,0.08)'}`,
                boxShadow: on ? `0 0 34px ${color}44` : 'none',
                color: on ? C.text : done ? '#C9D6F0' : C.muted,
                fontSize: 27,
                fontWeight: on ? 700 : 500,
              }}
            >
              <span
                style={{
                  width: 12,
                  height: 12,
                  borderRadius: 99,
                  background: on || done ? color : 'rgba(255,255,255,0.2)',
                  boxShadow: on ? `0 0 14px ${color}` : 'none',
                }}
              />
              {it.label}
              {done && <span style={{marginLeft: 'auto', color, fontSize: 22}}>✓</span>}
            </div>
          );
        })}
      </div>
    </div>
  );
};

export const Badge: React.FC<{at: number; text: string; color?: string; style?: React.CSSProperties; size?: number}> = ({
  at,
  text,
  color = C.green,
  style,
  size = 30,
}) => {
  const t = useT();
  const p = ip(t, [at, at + 0.45], [0, 1], Easing.out(Easing.back(2)));
  return (
    <div
      style={{
        position: 'absolute',
        fontFamily: FONT,
        fontWeight: 800,
        fontSize: size,
        color: '#04101C',
        background: color,
        borderRadius: 14,
        padding: `${size * 0.45}px ${size * 0.8}px`,
        boxShadow: `0 10px 40px ${color}77`,
        transform: `scale(${p})`,
        opacity: ip(t, [at, at + 0.2], [0, 1]),
        whiteSpace: 'nowrap',
        ...style,
      }}
    >
      {text}
    </div>
  );
};
