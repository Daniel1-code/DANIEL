import React from 'react';
import {AbsoluteFill, Easing, Img, Sequence, staticFile, useCurrentFrame, random} from 'remotion';
import data from './data.json';
import {
  AppView,
  Background,
  Badge,
  C,
  Chip,
  Device,
  ease,
  f,
  FONT,
  FPS,
  FULL,
  GRAD,
  ip,
  Logo,
  SceneFade,
  TabRail,
  useT,
  Wordmark,
  Words,
} from './kit';

/** Text shown at the end, under the steps. Change it to your website, e-mail or phone. */
export const CONTACT = 'Dan Consult Intelligence';

// Scene boundaries (seconds, absolute) aligned on the voice-over.
const SC = {
  intro: [0, 13.6],
  pain: [13.6, 26.3],
  reveal: [26.3, 34.3],
  flow: [34.3, 44.2],
  dash: [44.2, 56.4],
  model: [56.4, 67.6],
  metre: [67.6, 77.4],
  prix: [77.4, 90.0],
  chantier: [90.0, 102.8],
  collab: [102.8, 111.1],
  export: [111.1, 120.2],
  who: [120.2, 134.5],
  value: [134.5, 148.8],
  cta: [148.8, 163.2],
  outro: [163.2, data.total],
} as const;

const Scene: React.FC<{k: keyof typeof SC; children: React.ReactNode; fade?: boolean}> = ({k, children, fade = true}) => {
  const [a, b] = SC[k];
  const dur = b - a;
  return (
    <Sequence from={f(a)} durationInFrames={f(dur) + 1} name={k}>
      {fade ? <SceneFade dur={dur}>{children}</SceneFade> : children}
    </Sequence>
  );
};

/* ================================================================== */
export const Film: React.FC = () => {
  const fr = useCurrentFrame();
  const t = fr / FPS;
  const painTint = ip(t, [13.4, 14.4], [0, 1]) * ip(t, [26.0, 26.6], [1, 0]);
  const flash = ip(t, [26.35, 26.45], [0, 1]) * ip(t, [26.45, 27.3], [1, 0]);
  const endFade = ip(t, [data.total - 1.2, data.total], [0, 1]);
  return (
    <AbsoluteFill style={{background: C.bg, fontFamily: FONT}}>
      <Background tint={painTint} />
      <Scene k="intro"><Intro /></Scene>
      <Scene k="pain"><Pain /></Scene>
      <Scene k="reveal"><Reveal /></Scene>
      <Scene k="flow"><Flow /></Scene>
      <Scene k="dash"><Dash /></Scene>
      <Scene k="model"><Model /></Scene>
      <Scene k="metre"><Metre /></Scene>
      <Scene k="prix"><Prix /></Scene>
      <Scene k="chantier"><Chantier /></Scene>
      <Scene k="collab"><Collab /></Scene>
      <Scene k="export"><Export /></Scene>
      <Scene k="who"><Who /></Scene>
      <Scene k="value"><Value /></Scene>
      <Scene k="cta"><Cta /></Scene>
      <Scene k="outro"><Outro /></Scene>
      <SectionTag />
      <Captions />
      <AbsoluteFill style={{background: 'white', opacity: flash * 0.85, pointerEvents: 'none'}} />
      <AbsoluteFill style={{background: 'black', opacity: endFade}} />
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* Captions + section tag                                              */
/* ------------------------------------------------------------------ */
const Captions: React.FC = () => {
  const t = useCurrentFrame() / FPS;
  const c = data.caps.find((x) => t >= x.t - 0.15 && t <= x.e + 0.25);
  if (!c) return null;
  const p = ip(t, [c.t - 0.15, c.t + 0.15], [0, 1]) * ip(t, [c.e, c.e + 0.25], [1, 0]);
  return (
    <div style={{position: 'absolute', left: 0, right: 0, bottom: 46, display: 'flex', justifyContent: 'center', opacity: p}}>
      <div
        style={{
          fontFamily: FONT,
          fontSize: 31,
          fontWeight: 500,
          color: '#F4F8FF',
          background: 'rgba(4,9,22,0.72)',
          border: '1px solid rgba(255,255,255,0.08)',
          padding: '12px 28px',
          borderRadius: 14,
          maxWidth: 1500,
          textAlign: 'center',
          transform: `translateY(${(1 - p) * 10}px)`,
          textShadow: '0 2px 8px rgba(0,0,0,0.6)',
        }}
      >
        {c.text}
      </div>
    </div>
  );
};

const TAGS: [number, number, string][] = [
  [SC.dash[0], SC.dash[1], 'Tableau de bord'],
  [SC.model[0], SC.model[1], 'Maquette 3D'],
  [SC.metre[0], SC.metre[1], 'Étape 2 · Métré'],
  [SC.prix[0], SC.prix[1], 'Étape 3 · Prix & devis'],
  [SC.chantier[0], SC.chantier[1], 'Étapes 4-5 · Planning & chantier'],
  [SC.collab[0], SC.collab[1], 'Tout le projet'],
  [SC.export[0], SC.export[1], 'Exports & interface'],
  [SC.who[0], SC.who[1], 'Pour qui ?'],
  [SC.value[0], SC.value[1], 'Le vrai prix'],
  [SC.cta[0], SC.cta[1], 'Obtenir DanCI'],
];

const SectionTag: React.FC = () => {
  const t = useCurrentFrame() / FPS;
  const showLogo = ip(t, [34.3, 35.0], [0, 1]) * ip(t, [163.0, 163.5], [1, 0]);
  const tag = TAGS.find(([a, b]) => t >= a && t < b);
  return (
    <>
      <div style={{position: 'absolute', right: 56, top: 40, display: 'flex', alignItems: 'center', gap: 12, opacity: showLogo}}>
        <Logo size={46} />
        <Wordmark size={34} />
      </div>
      {tag && (
        <div
          style={{
            position: 'absolute',
            left: 60,
            top: 46,
            display: 'flex',
            alignItems: 'center',
            gap: 14,
            fontFamily: FONT,
            fontSize: 22,
            fontWeight: 700,
            letterSpacing: 3,
            textTransform: 'uppercase',
            color: C.cyan,
            opacity: ip(t, [tag[0] + 0.2, tag[0] + 0.7], [0, 1]) * ip(t, [tag[1] - 0.5, tag[1] - 0.1], [1, 0]),
            transform: `translateX(${ip(t, [tag[0] + 0.2, tag[0] + 0.8], [-30, 0])}px)`,
          }}
        >
          <span style={{width: ip(t, [tag[0] + 0.2, tag[0] + 1.0], [0, 48]), height: 3, background: GRAD, borderRadius: 3}} />
          {tag[2]}
        </div>
      )}
    </>
  );
};

/* ------------------------------------------------------------------ */
/* 01 — Intro                                                          */
/* ------------------------------------------------------------------ */
const Intro: React.FC = () => {
  const t = useT();
  const q = ip(t, [8.6, 9.3], [1, 0]);
  return (
    <AbsoluteFill>
      <div style={{opacity: q, filter: `blur(${(1 - q) * 10}px)`}}>
        <Device x={760} y={170} rotY={-16} rotX={4} inAt={0.2}>
          <AppView
            W={1060}
            sceneEnd={13.6}
            clips={[{at: 0, still: 'still_0.5.png'}]}
            focus={[
              {at: 0, cx: 960, cy: 520, z: 1.05},
              {at: 9, cx: 900, cy: 560, z: 1.35},
            ]}
          />
        </Device>
        <div style={{position: 'absolute', left: 110, top: 300, width: 640}}>
          <Words text="Vos projets." at={1.6} size={84} weight={300} />
          <Words text="Sur Revit." at={2.3} size={96} weight={800} grad />
        </div>
        <Chip at={2.9} color={C.violet} style={{left: 110, top: 600}}>Entreprise</Chip>
        <Chip at={3.6} color={C.cyan} style={{left: 360, top: 600}}>Bureau d'études</Chip>
        <Chip at={4.2} color={C.pink} style={{left: 110, top: 690}}>Freelance</Chip>
        <Chip at={4.7} color={C.amber} style={{left: 330, top: 690}}>Consultant</Chip>
      </div>
      <div style={{position: 'absolute', left: 0, right: 0, top: 360, textAlign: 'center'}}>
        <Words text="Combien va coûter ce projet," at={8.9} size={92} weight={300} style={{justifyContent: 'center'}} />
        <Words text="vraiment ?" at={9.8} size={128} weight={800} grad />
      </div>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 02 — The manual way                                                 */
/* ------------------------------------------------------------------ */
const Pain: React.FC = () => {
  const t = useT();
  const rows = 11;
  const cols = 7;
  const day = Math.min(5, 1 + Math.floor(ip(t, [3, 10], [0, 4.99], (x) => x)));
  const err = ip(t, [7.6, 7.9], [0, 1]);
  return (
    <AbsoluteFill>
      <div style={{position: 'absolute', left: 110, top: 170}}>
        <Words text="Le métré," at={0.2} size={70} weight={300} />
        <Words text="encore à la main." at={0.6} size={84} weight={800} color="#FFD3DA" />
      </div>
      {/* fake spreadsheet */}
      <div
        style={{
          position: 'absolute',
          left: 900,
          top: 160,
          width: 900,
          padding: 18,
          borderRadius: 18,
          background: 'rgba(20,12,24,0.85)',
          border: '1px solid rgba(255,120,140,0.25)',
          transform: `perspective(1800px) rotateY(-12deg) rotateX(6deg) translateY(${ip(t, [0, 0.8], [40, 0])}px)`,
          opacity: ip(t, [0, 0.6], [0, 1]),
          boxShadow: '0 40px 120px rgba(0,0,0,0.6)',
        }}
      >
        {new Array(rows).fill(0).map((_, r) => (
          <div key={r} style={{display: 'flex', gap: 6, marginBottom: 6}}>
            {new Array(cols).fill(0).map((__, c) => {
              const at = 0.6 + (r * cols + c) * 0.11 + random(`c${r}-${c}`) * 0.6;
              const filled = t > at;
              const isErr = r === 6 && c === 4;
              const val = (random(`v${r}${c}`) * 900 + 10).toFixed(c % 2 ? 2 : 0).replace('.', ',');
              return (
                <div
                  key={c}
                  style={{
                    flex: c === 0 ? 2.2 : 1,
                    height: 44,
                    borderRadius: 6,
                    background: isErr && err > 0 ? `rgba(244,63,94,${0.25 + 0.35 * Math.abs(Math.sin(t * 6))})` : r === 0 ? 'rgba(255,255,255,0.09)' : 'rgba(255,255,255,0.04)',
                    border: isErr && err > 0 ? `2px solid ${C.red}` : '1px solid rgba(255,255,255,0.05)',
                    color: r === 0 ? '#FFB8C4' : '#D7DCEB',
                    fontSize: 19,
                    fontFamily: 'monospace',
                    display: 'flex',
                    alignItems: 'center',
                    padding: '0 10px',
                    opacity: filled || r === 0 ? 1 : 0.35,
                  }}
                >
                  {r === 0
                    ? ['Ouvrage', 'Long.', 'Larg.', 'Haut.', 'Qté', 'P.U.', 'Total'][c]
                    : filled
                      ? c === 0
                        ? `Poteau P${r}${c}`
                        : isErr && err > 0
                          ? '#ERREUR'
                          : val
                      : ''}
                </div>
              );
            })}
          </div>
        ))}
      </div>
      {/* day counter */}
      <div style={{position: 'absolute', left: 110, top: 470, fontFamily: FONT, color: C.text, opacity: ip(t, [2.6, 3.2], [0, 1])}}>
        <div style={{fontSize: 28, color: '#FFB8C4', fontWeight: 600, letterSpacing: 3}}>MÉTRÉ MANUEL</div>
        <div style={{fontSize: 150, fontWeight: 800, letterSpacing: -6, lineHeight: 1}}>
          Jour {day}
          <span style={{fontSize: 60, color: C.muted, fontWeight: 400}}> / …</span>
        </div>
      </div>
      <Chip at={3.4} color={C.red} style={{left: 110, top: 700}}>Mesurer</Chip>
      <Chip at={4.6} color={C.red} style={{left: 330, top: 700}}>Ressaisir</Chip>
      <Chip at={5.9} color={C.red} style={{left: 560, top: 700}}>Revérifier</Chip>
      <Badge at={8.4} text="Une erreur  →  votre marge" color={C.red} style={{left: 1080, top: 820, color: 'white'}} size={34} />
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 03 — Reveal                                                         */
/* ------------------------------------------------------------------ */
const Reveal: React.FC = () => {
  const t = useT();
  const draw = ip(t, [0.1, 1.4], [0, 1], Easing.inOut(Easing.cubic));
  const up = ip(t, [4.0, 5.0], [0, 1]);
  const ringP = ip(t, [0.1, 2.0], [0, 1]);
  return (
    <AbsoluteFill>
      <div
        style={{
          position: 'absolute',
          left: 0,
          right: 0,
          top: 220 - up * 150,
          display: 'flex',
          flexDirection: 'column',
          alignItems: 'center',
          transform: `scale(${1 - up * 0.35})`,
        }}
      >
        <div style={{position: 'relative'}}>
          {[0, 1, 2].map((i) => (
            <div
              key={i}
              style={{
                position: 'absolute',
                left: 110 - (120 + i * 70) * ringP,
                top: 110 - (120 + i * 70) * ringP,
                width: (240 + i * 140) * ringP,
                height: (240 + i * 140) * ringP,
                borderRadius: 999,
                border: `1.5px solid rgba(46,230,245,${0.5 - i * 0.14})`,
                opacity: 1 - ringP * 0.6,
              }}
            />
          ))}
          <Logo size={220} draw={draw} glow={1.5} />
        </div>
        <div style={{marginTop: 24, opacity: ip(t, [0.9, 1.5], [0, 1]), transform: `translateY(${ip(t, [0.9, 1.6], [30, 0])}px)`}}>
          <Wordmark size={150} />
        </div>
        <Words text="Métré & BOQ depuis votre maquette Revit" at={2.0} size={44} weight={400} color={C.muted} stagger={0.05} />
      </div>
      <Device x={360} y={1080 - up * 620} rotX={10} inAt={4.0}>
        <AppView W={1200} sceneEnd={8} clips={[{at: 4.0, from: 1.1, rate: 0.55}]} />
      </Device>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 04 — The 6-step flow                                                */
/* ------------------------------------------------------------------ */
const STEP_ICONS: Record<string, React.ReactNode> = {
  Maquette: <path d="M12 3 21 8v8l-9 5-9-5V8l9-5Zm0 0v18M3 8l9 5 9-5" />,
  Métré: <path d="M3 17 17 3l4 4L7 21l-4-4Zm4-4 2 2m1-5 2 2m1-5 2 2" />,
  Prix: <path d="M12 3v18M17 7H9.5a3 3 0 0 0 0 6h5a3 3 0 0 1 0 6H6" />,
  Devis: <path d="M6 3h9l4 4v14H6V3Zm9 0v4h4M9 12h7M9 16h7" />,
  'Planning 4D': <path d="M4 5h16v15H4V5Zm0 5h16M9 3v4m6-4v4M8 14h4v3H8z" />,
  Suivi: <path d="M3 20h18M5 20V10h3v10m3 0V6h3v14m3 0v-7h3v7" />,
};

const Flow: React.FC = () => {
  const t = useT();
  const steps = [
    ['Maquette', 3.3, C.cyan],
    ['Métré', 4.2, C.teal],
    ['Prix', 5.0, C.violet],
    ['Devis', 5.7, C.pink],
    ['Planning 4D', 6.6, C.amber],
    ['Suivi', 7.9, C.green],
  ] as const;
  const x0 = 210;
  const gap = 300;
  const line = ip(t, [3.1, 8.4], [0, 1], (x) => x);
  return (
    <AbsoluteFill>
      <div style={{position: 'absolute', left: 0, right: 0, top: 170, textAlign: 'center'}}>
        <Words text="Un seul flux." at={0.3} size={88} weight={300} style={{justifyContent: 'center'}} />
        <Words text="Six étapes." at={1.2} size={88} weight={800} grad />
      </div>
      <div style={{position: 'absolute', left: x0, top: 598, width: gap * 5, height: 4, background: 'rgba(255,255,255,0.08)', borderRadius: 4}} />
      <div style={{position: 'absolute', left: x0, top: 598, width: gap * 5 * line, height: 4, background: GRAD, borderRadius: 4, boxShadow: `0 0 20px ${C.cyan}`}} />
      {steps.map(([label, at, col], i) => {
        const p = ip(t, [at - 0.1, at + 0.45], [0, 1], Easing.out(Easing.back(1.8)));
        const lit = ip(t, [at, at + 0.3], [0, 1]);
        return (
          <div
            key={label}
            style={{position: 'absolute', left: x0 + i * gap - 80, top: 520, width: 160, display: 'flex', flexDirection: 'column', alignItems: 'center'}}
          >
            <div
              style={{
                width: 156,
                height: 156,
                borderRadius: 40,
                background: `linear-gradient(145deg, ${col}${lit > 0.5 ? '40' : '10'}, rgba(10,18,40,0.9))`,
                border: `2px solid ${col}`,
                boxShadow: `0 0 ${50 * lit}px ${col}88`,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                transform: `scale(${0.5 + 0.5 * p}) translateY(-38px)`,
                opacity: ip(t, [at - 0.1, at + 0.2], [0, 1]),
              }}
            >
              <svg width={74} height={74} viewBox="0 0 24 24" fill="none" stroke={col} strokeWidth={1.6} strokeLinecap="round" strokeLinejoin="round">
                {STEP_ICONS[label]}
              </svg>
            </div>
            <div style={{marginTop: 4, fontSize: 18, fontWeight: 700, color: col, letterSpacing: 3, opacity: p}}>0{i + 1}</div>
            <div style={{marginTop: 4, fontSize: 32, fontWeight: 700, color: C.text, opacity: p, whiteSpace: 'nowrap'}}>{label}</div>
          </div>
        );
      })}
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 05 — Dashboard                                                      */
/* ------------------------------------------------------------------ */
const Dash: React.FC = () => (
  <AbsoluteFill>
    <Device x={180} y={150} rotX={3} inAt={0}>
      <AppView
        W={1560}
        sceneEnd={12.2}
        clips={[
          {at: 0, from: 18.7, rate: 0.5},
          {at: 2.6, still: 'still_20.png'},
        ]}
        focus={[
          FULL,
          {at: 3.6, cx: 380, cy: 440, z: 2.1},
          {at: 6.6, cx: 1420, cy: 440, z: 2.1},
          {at: 9.6, cx: 1520, cy: 380, z: 2.5},
          {at: 11.8, ...{cx: FULL.cx, cy: FULL.cy, z: 1}},
        ]}
        callouts={[
          {at: 3.8, x: 140, y: 405, w: 220, h: 85, label: 'Total HT', until: 6.2},
          {at: 4.8, x: 378, y: 405, w: 220, h: 85, label: 'Total TTC', until: 6.2, color: C.violet},
          {at: 6.9, x: 1565, y: 405, w: 225, h: 85, label: 'Ratio acier', until: 9.2, color: C.amber},
          {at: 7.9, x: 1095, y: 405, w: 215, h: 100, label: 'Fiabilité du métré', until: 9.2, color: C.green, side: 'bottom'},
          {at: 9.9, x: 1430, y: 325, w: 182, h: 58, label: 'Note de santé du devis', until: 11.6, color: C.pink, side: 'bottom'},
        ]}
      />
    </Device>
  </AbsoluteFill>
);

/* ------------------------------------------------------------------ */
/* 06 — 3D model                                                       */
/* ------------------------------------------------------------------ */
const QtyCard: React.FC<{at: number; label: string; value: string; unit: string; col: string; x: number; y: number}> = ({at, label, value, unit, col, x, y}) => {
  const t = useT();
  const p = ip(t, [at, at + 0.55], [0, 1], Easing.out(Easing.back(1.6)));
  return (
    <div
      style={{
        position: 'absolute',
        left: x,
        top: y,
        width: 330,
        padding: '22px 28px',
        borderRadius: 20,
        background: 'rgba(8,16,36,0.88)',
        border: `1.5px solid ${col}`,
        boxShadow: `0 0 40px ${col}44, 0 30px 60px rgba(0,0,0,0.5)`,
        transform: `translateX(${(1 - p) * 60}px) scale(${0.85 + 0.15 * p})`,
        opacity: ip(t, [at, at + 0.3], [0, 1]),
        fontFamily: FONT,
      }}
    >
      <div style={{fontSize: 22, color: col, fontWeight: 700, letterSpacing: 2, textTransform: 'uppercase'}}>{label}</div>
      <div style={{fontSize: 64, fontWeight: 800, color: C.text, letterSpacing: -2}}>
        {value}
        <span style={{fontSize: 30, color: C.muted, fontWeight: 500}}> {unit}</span>
      </div>
      <div style={{fontSize: 18, color: C.muted}}>lu dans la maquette</div>
    </div>
  );
};

const Model: React.FC = () => (
  <AbsoluteFill>
    <Device x={110} y={150} rotY={8} inAt={0}>
      <AppView
        W={1300}
        sceneEnd={11.2}
        drift={false}
        clips={[
          {at: 0, from: 5.6, rate: 1},
          {at: 6.0, from: 59.0, rate: 1},
          {at: 9.0, from: 67.2, rate: 0.9},
        ]}
        focus={[
          {at: 0, cx: 625, cy: 700, z: 1.55},
          {at: 5.99, cx: 625, cy: 700, z: 1.55},
          {at: 6.0, cx: 700, cy: 560, z: 1.7},
        ]}
      />
    </Device>
    <QtyCard at={4.1} label="Béton" value="424,4" unit="m³" col={C.cyan} x={1480} y={190} />
    <QtyCard at={4.9} label="Coffrage" value="677" unit="m²" col={C.amber} x={1480} y={400} />
    <QtyCard at={5.8} label="Armatures" value="28,1" unit="t" col={C.pink} x={1480} y={610} />
    <Badge at={8.2} text="✓  Pas recopié. Lu." color={C.green} style={{left: 1500, top: 830}} />
  </AbsoluteFill>
);

/* ------------------------------------------------------------------ */
/* 07 — Métré                                                          */
/* ------------------------------------------------------------------ */
const Metre: React.FC = () => (
  <AbsoluteFill>
    <TabRail
      x={90}
      y={230}
      num="2"
      title="MÉTRÉ"
      color={C.teal}
      items={[
        {label: 'BOQ (quantités)', at: 0.4},
        {label: 'Par niveau', at: 3.4},
        {label: 'BOQ descriptif', at: 5.2},
        {label: 'Forfaits', at: 6.4},
      ]}
    />
    <Device x={600} y={170} rotY={-7} inAt={0.1}>
      <AppView
        W={1240}
        sceneEnd={9.8}
        clips={[
          {at: 0, from: 22.0, rate: 0.5},
          {at: 3.4, from: 23.0, rate: 0.45},
          {at: 5.2, from: 24.0, rate: 0.5},
          {at: 6.4, from: 25.0, rate: 0.5},
        ]}
        focus={[{at: 0, cx: 1000, cy: 470, z: 1.25}]}
      />
    </Device>
    <Badge at={7.9} text="0 ressaisie" color={C.teal} style={{left: 1480, top: 860}} size={36} />
  </AbsoluteFill>
);

/* ------------------------------------------------------------------ */
/* 08 — Prix & devis                                                   */
/* ------------------------------------------------------------------ */
const Prix: React.FC = () => (
  <AbsoluteFill>
    <TabRail
      x={90}
      y={230}
      num="3"
      title="PRIX & DEVIS"
      color={C.violet}
      items={[
        {label: 'Bordereau des prix (BPU)', at: 0.6},
        {label: 'Sous-détail des prix', at: 2.6},
        {label: 'Temps unitaires', at: 4.3},
        {label: 'Validation et visas', at: 7.9},
      ]}
    />
    <Device x={600} y={170} rotY={-7} inAt={0.1}>
      <AppView
        W={1240}
        sceneEnd={12.6}
        clips={[
          {at: 0, from: 25.8, rate: 0.3},
          {at: 4.3, from: 26.9, rate: 0.3},
          {at: 7.9, from: 27.9, rate: 0.3},
        ]}
        focus={[
          {at: 0, cx: 1000, cy: 470, z: 1.25},
          {at: 8.2, cx: 900, cy: 420, z: 1.5},
        ]}
      />
    </Device>
    <Badge at={10.0} text="✓  Devis validé" color={C.violet} style={{left: 1470, top: 860, color: 'white'}} size={36} />
  </AbsoluteFill>
);

/* ------------------------------------------------------------------ */
/* 09 — Planning & chantier                                            */
/* ------------------------------------------------------------------ */
const Chantier: React.FC = () => (
  <AbsoluteFill>
    <TabRail
      x={90}
      y={200}
      num="4·5"
      title="PLANNING & CHANTIER"
      color={C.amber}
      items={[
        {label: 'Planning 4D', at: 0.3},
        {label: 'Suivi de chantier', at: 3.8},
        {label: 'Situations de travaux', at: 7.4},
        {label: 'Avenants', at: 9.5},
        {label: 'Trésorerie', at: 10.8},
      ]}
    />
    <Device x={600} y={170} rotY={-7} inAt={0.1}>
      <AppView
        W={1240}
        sceneEnd={12.8}
        clips={[
          {at: 0, from: 29.0, rate: 0.3},
          {at: 3.6, still: 'still_30.png'},
          {at: 7.4, from: 31.0, rate: 0.35},
          {at: 9.5, from: 34.0, rate: 0.35},
        ]}
        focus={[
          {at: 0, cx: 1000, cy: 470, z: 1.2},
          {at: 4.4, cx: 880, cy: 380, z: 1.7},
          {at: 7.4, cx: 1000, cy: 470, z: 1.2},
        ]}
        callouts={[{at: 4.6, x: 372, y: 374, w: 1022, h: 42, label: '67 % réalisé · avancement réel', until: 7.0, color: C.green, side: 'bottom'}]}
      />
    </Device>
  </AbsoluteFill>
);

/* ------------------------------------------------------------------ */
/* 10 — Everything in one place                                        */
/* ------------------------------------------------------------------ */
const Collab: React.FC = () => {
  const t = useT();
  const tiles = [
    ['Sous-traitants', 'still_36.2.png', 0.2, C.cyan],
    ['Plans & documents', 'still_37.2.png', 1.2, C.violet],
    ['Journal de chantier', 'still_35.2.png', 2.4, C.amber],
    ['Analyses en temps réel', 'still_17.6.png', 3.6, C.pink],
  ] as const;
  const conv = ip(t, [5.2, 6.4], [0, 1], Easing.inOut(Easing.cubic));
  return (
    <AbsoluteFill>
      {tiles.map(([label, src, at, col], i) => {
        const p = ip(t, [at, at + 0.7], [0, 1]);
        const gx = 150 + (i % 2) * 830;
        const gy = 150 + Math.floor(i / 2) * 400;
        const x = gx + (660 - gx) * conv * 0.9 + (1 - p) * (i % 2 ? 80 : -80);
        const y = gy + (330 - gy) * conv * 0.9;
        const s = 1 - conv * 0.35;
        return (
          <div
            key={label}
            style={{
              position: 'absolute',
              left: x,
              top: y,
              width: 760,
              opacity: p * (1 - conv * 0.75),
              transform: `perspective(1600px) rotateY(${(i % 2 ? -1 : 1) * 8}deg) scale(${s})`,
            }}
          >
            <div style={{borderRadius: 16, overflow: 'hidden', border: `1.5px solid ${col}`, boxShadow: `0 0 40px ${col}33`, height: 340, position: 'relative'}}>
              <Img
                src={staticFile(src)}
                style={{width: 1100, position: 'absolute', left: -330, top: -60, transform: `scale(${1 + t * 0.01})`}}
              />
            </div>
            <div style={{position: 'absolute', left: 20, bottom: 20, background: col, color: '#061020', fontWeight: 800, fontSize: 26, padding: '8px 18px', borderRadius: 10}}>
              {label}
            </div>
          </div>
        );
      })}
      <div style={{position: 'absolute', left: 0, right: 0, top: 410, textAlign: 'center', opacity: conv}}>
        <Words text="Tout votre projet," at={5.4} size={80} weight={300} />
        <Words text="au même endroit." at={5.9} size={96} weight={800} grad />
      </div>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 11 — Exports & theme                                                */
/* ------------------------------------------------------------------ */
const FileBadge: React.FC<{at: number; ext: string; col: string; x: number}> = ({at, ext, col, x}) => {
  const t = useT();
  const p = ip(t, [at, at + 0.7], [0, 1], Easing.out(Easing.back(1.5)));
  const out = ip(t, [5.0, 5.5], [1, 0]);
  return (
    <div
      style={{
        position: 'absolute',
        left: x,
        top: 760 - p * 60,
        width: 170,
        height: 210,
        borderRadius: 18,
        background: 'rgba(8,16,36,0.92)',
        border: `2px solid ${col}`,
        boxShadow: `0 0 40px ${col}55`,
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        opacity: p * out,
        transform: `scale(${p}) rotate(${(1 - p) * -12}deg)`,
        fontFamily: FONT,
      }}
    >
      <svg width={70} height={84} viewBox="0 0 24 28" fill="none" stroke={col} strokeWidth={1.5}>
        <path d="M3 1h12l6 6v20H3V1Zm12 0v6h6" />
      </svg>
      <div style={{marginTop: 12, fontSize: 34, fontWeight: 800, color: col}}>{ext}</div>
    </div>
  );
};

const Export: React.FC = () => {
  const t = useT();
  const wipe = ip(t, [5.6, 6.9], [0, 1], Easing.inOut(Easing.cubic));
  return (
    <AbsoluteFill>
      <Device x={180} y={150} rotX={3} inAt={0}>
        <div style={{position: 'relative'}}>
          <AppView
            W={1560}
            sceneEnd={9.1}
            clips={[{at: 0, still: 'still_20.png'}]}
            focus={[FULL, {at: 1.0, cx: 1560, cy: 70, z: 2.7}, {at: 5.4, cx: FULL.cx, cy: FULL.cy, z: 1}]}
            callouts={[
              {at: 1.3, x: 1603, y: 45, w: 202, h: 30, label: 'Excel · PDF · Word', color: C.green, side: 'bottom', until: 4.9},
              {at: 2.3, x: 1368, y: 45, w: 107, h: 30, label: 'Devis Word', color: C.cyan, side: 'bottom', until: 4.9},
              {at: 3.1, x: 1481, y: 45, w: 112, h: 30, label: 'Devis illustré', color: C.violet, until: 4.9},
            ]}
          />
          <div style={{position: 'absolute', inset: 0, clipPath: `polygon(0 0, ${wipe * 130}% 0, ${wipe * 130 - 30}% 100%, 0 100%)`}}>
            <AppView W={1560} sceneEnd={9.1} clips={[{at: 0, still: 'still_46.png'}]} />
          </div>
        </div>
      </Device>
      <FileBadge at={1.6} ext="XLSX" col={C.green} x={1180} />
      <FileBadge at={2.4} ext="PDF" col={C.red} x={1380} />
      <FileBadge at={3.2} ext="DOCX" col={C.cyan} x={1580} />
      <Chip at={5.4} color={C.violet} style={{left: 230, top: 880}}>Thème sombre</Chip>
      <Chip at={6.5} color={C.amber} style={{left: 520, top: 880}}>Thème clair</Chip>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 12 — Who is it for                                                  */
/* ------------------------------------------------------------------ */
const WHO_ICONS = {
  ent: <path d="M3 21h18M5 21V7l7-4 7 4v14M9 9h1m4 0h1M9 13h1m4 0h1M9 17h1m4 0h1" />,
  bet: <path d="M4 20 20 4M7 4h13v13M4 14l6 6M4 9l11 11" />,
  free: <path d="M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8Zm-7 9a7 7 0 0 1 14 0M17 7l3-3m0 0v3m0-3h-3" />,
};

const Who: React.FC = () => {
  const cards = [
    {k: 'ent', title: 'Entreprise', line: 'Répondez plus vite aux appels d’offres', at: 0.3, col: C.cyan},
    {k: 'bet', title: 'Bureau d’études', line: 'Des estimations traçables, ligne par ligne', at: 4.3, col: C.violet},
    {k: 'free', title: 'Freelance & consultant', line: 'Le rendu d’un grand cabinet, seul', at: 8.3, col: C.pink},
  ] as const;
  const t = useT();
  return (
    <AbsoluteFill>
      <div style={{position: 'absolute', left: 0, right: 0, top: 130, textAlign: 'center'}}>
        <Words text="Un outil," at={0.0} size={64} weight={300} />
        <Words text="pour chaque façon de travailler." at={0.4} size={76} weight={800} grad />
      </div>
      {cards.map((c, i) => {
        const p = ip(t, [c.at, c.at + 0.8], [0, 1], Easing.out(Easing.back(1.3)));
        const active = t >= c.at && (i === 2 || t < cards[i + 1].at);
        return (
          <div
            key={c.k}
            style={{
              position: 'absolute',
              left: 150 + i * 560,
              top: 400,
              width: 500,
              height: 460,
              borderRadius: 28,
              padding: 40,
              boxSizing: 'border-box',
              background: `linear-gradient(160deg, ${c.col}${active ? '2E' : '14'}, rgba(8,14,32,0.92) 60%)`,
              border: `2px solid ${active ? c.col : c.col + '55'}`,
              boxShadow: active ? `0 0 70px ${c.col}55` : '0 30px 60px rgba(0,0,0,0.4)',
              transform: `perspective(1400px) rotateX(${(1 - p) * 30}deg) translateY(${(1 - p) * 120}px) scale(${active ? 1.03 : 1})`,
              opacity: ip(t, [c.at, c.at + 0.4], [0, 1]),
              fontFamily: FONT,
            }}
          >
            <div
              style={{
                width: 110,
                height: 110,
                borderRadius: 30,
                border: `2px solid ${c.col}`,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                background: `${c.col}18`,
              }}
            >
              <svg width={62} height={62} viewBox="0 0 24 24" fill="none" stroke={c.col} strokeWidth={1.6} strokeLinecap="round" strokeLinejoin="round">
                {WHO_ICONS[c.k]}
              </svg>
            </div>
            <div style={{marginTop: 40, fontSize: 46, fontWeight: 800, color: C.text, letterSpacing: -1}}>{c.title}</div>
            <div style={{marginTop: 18, fontSize: 30, fontWeight: 400, color: '#C5D2EE', lineHeight: 1.3}}>{c.line}</div>
          </div>
        );
      })}
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 13 — Value / price of time                                          */
/* ------------------------------------------------------------------ */
const Value: React.FC = () => {
  const t = useT();
  const n = Math.round(ip(t, [6.2, 8.2], [0, 210], Easing.out(Easing.cubic)));
  const sec = ip(t, [6.2, 8.2], [0, 1.6], Easing.out(Easing.cubic)).toFixed(1).replace('.', ',');
  const pages = Math.floor(ip(t, [3.6, 6.0], [0, 5], (x) => x));
  const L = ip(t, [3.2, 3.9], [0, 1]);
  const R = ip(t, [5.6, 6.3], [0, 1]);
  const fin = ip(t, [9.6, 10.3], [0, 1]);
  return (
    <AbsoluteFill>
      <div style={{position: 'absolute', left: 0, right: 0, top: 120, textAlign: 'center', opacity: 1 - fin}}>
        <Words text="Le vrai prix d'un métré," at={0.2} size={66} weight={300} />
        <Words text="c'est votre temps." at={1.4} size={84} weight={800} grad />
      </div>
      {/* manual */}
      <div
        style={{
          position: 'absolute',
          left: 200,
          top: 370,
          width: 680,
          height: 440,
          borderRadius: 28,
          background: 'rgba(30,10,20,0.75)',
          border: '1.5px solid rgba(244,63,94,0.5)',
          opacity: L * (1 - fin),
          transform: `translateX(${(1 - L) * -60}px)`,
          fontFamily: FONT,
          padding: 44,
          boxSizing: 'border-box',
        }}
      >
        <div style={{fontSize: 26, fontWeight: 700, letterSpacing: 3, color: '#FF9FB0'}}>À LA MAIN</div>
        <div style={{display: 'flex', gap: 16, marginTop: 40}}>
          {new Array(5).fill(0).map((_, i) => (
            <div
              key={i}
              style={{
                width: 100,
                height: 120,
                borderRadius: 14,
                border: '1.5px solid rgba(255,160,176,0.5)',
                background: i < pages ? 'rgba(244,63,94,0.3)' : 'rgba(255,255,255,0.03)',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                fontSize: 44,
                fontWeight: 800,
                color: i < pages ? 'white' : 'rgba(255,255,255,0.2)',
              }}
            >
              J{i + 1}
            </div>
          ))}
        </div>
        <div style={{marginTop: 40, fontSize: 64, fontWeight: 800, color: C.text}}>Des jours</div>
      </div>
      {/* DanCI */}
      <div
        style={{
          position: 'absolute',
          left: 1040,
          top: 370,
          width: 680,
          height: 440,
          borderRadius: 28,
          background: 'linear-gradient(150deg, rgba(46,230,245,0.18), rgba(8,14,32,0.92) 65%)',
          border: `2px solid ${C.cyan}`,
          boxShadow: `0 0 60px ${C.cyan}44`,
          opacity: R * (1 - fin),
          transform: `translateX(${(1 - R) * 60}px)`,
          fontFamily: FONT,
          padding: 44,
          boxSizing: 'border-box',
        }}
      >
        <div style={{fontSize: 26, fontWeight: 700, letterSpacing: 3, color: C.cyan}}>AVEC DanCI</div>
        <div style={{display: 'flex', alignItems: 'baseline', gap: 20, marginTop: 26}}>
          <div style={{fontSize: 150, fontWeight: 800, color: C.text, letterSpacing: -6, lineHeight: 1}}>{n}</div>
          <div style={{fontSize: 34, color: C.muted}}>quantités lues</div>
        </div>
        <div style={{marginTop: 26, fontSize: 64, fontWeight: 800, background: GRAD, WebkitBackgroundClip: 'text', color: 'transparent'}}>
          en {sec} s
        </div>
        <div style={{marginTop: 14, fontSize: 19, color: C.muted}}>Mesuré sur le projet de démonstration</div>
      </div>
      <div style={{position: 'absolute', left: 0, right: 0, top: 380, textAlign: 'center', opacity: fin}}>
        <Words text="Chaque heure gagnée," at={9.7} size={80} weight={300} />
        <Words text="c'est de la marge retrouvée." at={10.3} size={96} weight={800} grad />
      </div>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 14 — How to get it                                                  */
/* ------------------------------------------------------------------ */
const Cta: React.FC = () => {
  const t = useT();
  const steps = [
    {n: '1', title: 'Demandez votre licence', sub: 'auprès de Dan Consult Intelligence', at: 2.7, col: C.cyan},
    {n: '2', title: 'Installez le module', sub: 'en quelques clics', at: 4.4, col: C.violet},
    {n: '3', title: 'Ouvrez l’onglet DanCI', sub: 'directement dans Revit', at: 6.2, col: C.pink},
  ];
  const rib = ip(t, [6.6, 7.4], [0, 1]);
  return (
    <AbsoluteFill>
      <div style={{position: 'absolute', left: 120, top: 150}}>
        <Words text="Obtenir DanCI," at={0.2} size={70} weight={300} />
        <Words text="c'est simple." at={0.7} size={92} weight={800} grad />
      </div>
      {steps.map((s, i) => {
        const p = ip(t, [s.at, s.at + 0.6], [0, 1], Easing.out(Easing.back(1.4)));
        return (
          <div
            key={s.n}
            style={{
              position: 'absolute',
              left: 120,
              top: 420 + i * 150,
              display: 'flex',
              alignItems: 'center',
              gap: 30,
              opacity: ip(t, [s.at, s.at + 0.3], [0, 1]),
              transform: `translateX(${(1 - p) * -80}px)`,
              fontFamily: FONT,
            }}
          >
            <div
              style={{
                width: 100,
                height: 100,
                borderRadius: 30,
                background: `${s.col}22`,
                border: `2px solid ${s.col}`,
                boxShadow: `0 0 30px ${s.col}55`,
                fontSize: 52,
                fontWeight: 800,
                color: s.col,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
              }}
            >
              {s.n}
            </div>
            <div>
              <div style={{fontSize: 48, fontWeight: 800, color: C.text, letterSpacing: -1}}>{s.title}</div>
              <div style={{fontSize: 28, color: C.muted}}>{s.sub}</div>
            </div>
          </div>
        );
      })}
      {/* The real Revit ribbon with the DanCI tab */}
      <div
        style={{
          position: 'absolute',
          left: 1000,
          top: 420,
          width: 820,
          height: 250,
          borderRadius: 20,
          overflow: 'hidden',
          border: `2px solid ${C.pink}`,
          boxShadow: `0 0 60px ${C.pink}44`,
          opacity: rib,
          transform: `perspective(1400px) rotateY(${(1 - rib) * -25}deg) scale(${0.9 + 0.1 * rib})`,
          background: '#1b1f2a',
        }}
      >
        <Img src={staticFile('still_0.5.png')} style={{position: 'absolute', width: 1920 * 1.6, left: -60 * 1.6, top: -14 * 1.6}} />
        <div
          style={{
            position: 'absolute',
            left: (88 - 60) * 1.6,
            top: (52 - 14) * 1.6,
            width: 410 * 1.6,
            height: 80 * 1.6,
            border: `3px solid ${C.pink}`,
            borderRadius: 8,
            boxShadow: `0 0 20px ${C.pink}`,
            opacity: ip(t, [7.4, 7.8], [0, 1]),
          }}
        />
      </div>
      <Badge at={9.4} text="Compatible Revit 2025 – 2027" color={C.cyan} style={{left: 1000, top: 720}} size={34} />
      <div
        style={{
          position: 'absolute',
          left: 1000,
          top: 830,
          fontFamily: FONT,
          fontSize: 34,
          fontWeight: 600,
          color: C.text,
          opacity: ip(t, [10.4, 11.0], [0, 1]),
        }}
      >
        {CONTACT}
      </div>
    </AbsoluteFill>
  );
};

/* ------------------------------------------------------------------ */
/* 15 — Outro                                                          */
/* ------------------------------------------------------------------ */
const Outro: React.FC = () => {
  const t = useT();
  const draw = ip(t, [0.0, 1.2], [0, 1], Easing.inOut(Easing.cubic));
  return (
    <AbsoluteFill style={{alignItems: 'center', justifyContent: 'center'}}>
      <div style={{display: 'flex', alignItems: 'center', gap: 34, transform: `translateY(-120px) scale(${ip(t, [0, 8], [1, 1.05], (x) => x)})`}}>
        <Logo size={170} draw={draw} glow={1.6} />
        <div style={{opacity: ip(t, [0.6, 1.3], [0, 1])}}>
          <Wordmark size={150} />
        </div>
      </div>
      <div style={{position: 'absolute', top: 600, left: 0, right: 0, textAlign: 'center'}}>
        <Words text="Votre maquette connaît déjà" at={1.0} size={58} weight={300} />
        <Words text="le prix de votre projet." at={1.8} size={70} weight={800} grad />
      </div>
      <div
        style={{
          position: 'absolute',
          top: 880,
          fontFamily: FONT,
          fontSize: 24,
          letterSpacing: 6,
          color: C.muted,
          textTransform: 'uppercase',
          opacity: ip(t, [3.4, 4.2], [0, 1]),
        }}
      >
        Maquette · Métré · Prix · Devis · Planning 4D · Suivi
      </div>
    </AbsoluteFill>
  );
};
