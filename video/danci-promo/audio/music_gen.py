import numpy as np, wave, sys
SR=48000; TOTAL=float(sys.argv[1]) if len(sys.argv)>1 else 172.0
N=int(SR*TOTAL); L=np.zeros(N); R=np.zeros(N)
rng=np.random.default_rng(7)
BPM=80; BEAT=60/BPM; BAR=4*BEAT
def mtof(m): return 440*2**((m-69)/12)
def add(sig,t0,pan=0.0,g=1.0):
    i=int(t0*SR)
    if i>=N: return
    s=sig[:N-i]*g
    L[i:i+len(s)]+=s*np.sqrt(0.5*(1-pan)); R[i:i+len(s)]+=s*np.sqrt(0.5*(1+pan))
def pad(notes,t0,dur,bright=0.5,g=0.06):
    n=int((dur+2.5)*SR); t=np.arange(n)/SR
    env=np.minimum(1,t/1.2)*np.where(t<dur,1,np.exp(-(t-dur)/0.9))
    out=np.zeros(n)
    for m in notes:
        for det in (-0.07,0,0.07):
            f=mtof(m+det)
            for h in range(1,9):
                if f*h>9000: break
                a=(1/h)*(bright**(h-1))
                out+=a*np.sin(2*np.pi*f*h*t+rng.uniform(0,6.28))
    lfo=1+0.15*np.sin(2*np.pi*0.2*t)
    return out*env*lfo*g/len(notes)
def piano(m,dur=2.5,g=0.18):
    n=int(dur*SR); t=np.arange(n)/SR; f=mtof(m); out=np.zeros(n)
    for h,a in [(1,1),(2,.45),(3,.2),(4,.12),(5,.05),(6,.03)]:
        fh=f*h*np.sqrt(1+0.0004*h*h)
        out+=a*np.sin(2*np.pi*fh*t)*np.exp(-t*(1.2+h*0.9))
    att=np.minimum(1,t/0.004)
    return out*att*g
def kick(g=0.5):
    n=int(0.5*SR); t=np.arange(n)/SR
    f=45+80*np.exp(-t*30); ph=2*np.pi*np.cumsum(f)/SR
    return np.sin(ph)*np.exp(-t*7)*g
def shaker(g=0.04):
    n=int(0.12*SR); t=np.arange(n)/SR; x=rng.standard_normal(n); x=np.diff(x,prepend=0); x=np.diff(x,prepend=0)
    return x*np.exp(-t*45)*np.minimum(1,t/0.01)*g
def bass(m,dur,g=0.16):
    n=int(dur*SR); t=np.arange(n)/SR; f=mtof(m)
    env=np.minimum(1,t/0.03)*np.minimum(1,(dur-t)/0.15).clip(0)
    return (np.sin(2*np.pi*f*t)+0.25*np.sin(4*np.pi*f*t))*env*g
# chords (midi). intro minor-ish, then uplifting D A Bm G
intro=[[47,54,59,62,66],[43,50,59,62,67],[50,57,62,66,69],[45,52,57,61,64]]   # Bm9 Gmaj7 Dadd9 A
main=[[50,57,62,66,69,76],[49,57,61,64,69,73],[47,54,62,66,71],[43,50,59,62,67,74]]  # D A/C# Bm G
roots_main=[38,37,35,31]; roots_intro=[35,31,38,33]
REVEAL=26.4
nbars=int(TOTAL/BAR)+1
for b in range(nbars):
    t0=b*BAR
    if t0>TOTAL-1: break
    if t0<REVEAL-0.5:
        ch=intro[b%4]; add(pad(ch,t0,BAR,bright=0.35,g=0.07),t0)
        if t0>=12: # low pulse in pain section
            for k in range(8):
                add(bass(roots_intro[b%4],BEAT/2*0.8,g=0.07),t0+k*BEAT/2)
        continue
    rb=b-int(REVEAL/BAR)
    ch=main[rb%4]
    end_phase = t0>=163.0
    add(pad(ch,t0,BAR if not end_phase else 8,bright=0.55,g=0.065),t0)
    if end_phase:
        # final chord with piano
        for i,m in enumerate([62,66,69,74,78]): add(piano(m,6,0.14),t0+i*0.12,pan=-0.3+0.15*i)
        add(bass(38,6,0.12),t0)
        break
    # arpeggio 8ths
    arp=[ch[1],ch[3],ch[4],ch[3]+12 if ch[3]+12<90 else ch[2],ch[2]+12,ch[4],ch[3],ch[2]]
    for k,m in enumerate(arp):
        add(piano(m+12,2.2,0.10 if t0<36 else 0.12),t0+k*BEAT/2,pan=0.35*np.sin(k*0.9))
    if t0>=35.5:
        add(bass(roots_main[rb%4],BAR*0.95,0.14),t0)
        for k in range(4):
            if k in (0,2): add(kick(0.42),t0+k*BEAT)
        for k in range(8):
            add(shaker(0.035 if k%2 else 0.022),t0+k*BEAT/2,pan=0.4)
    # soft melody bells in CTA build
    if 120<=t0<163 and rb%2==0:
        mel=[78,76,74,73] if rb%4==0 else [74,76,78,81]
        for k,m in enumerate(mel): add(piano(m,3,0.06),t0+k*BEAT,pan=-0.4)
# riser before reveal
n=int(4*SR); t=np.arange(n)/SR; x=rng.standard_normal(n); x=np.diff(x,prepend=0)
add(x*(t/4)**3*0.08,REVEAL-4)
# impact at reveal
add(kick(0.6),REVEAL); add(pad([38,50,57,62,66,69],REVEAL,0.5,bright=0.6,g=0.12),REVEAL)
# reverb
def reverb(x,secs=2.8,mix=0.28,seed=1):
    r=np.random.default_rng(seed); n=int(secs*SR); t=np.arange(n)/SR
    ir=r.standard_normal(n)*np.exp(-t*3.2/secs*2.3); ir[:int(0.02*SR)]*=np.linspace(0,1,int(0.02*SR))
    ir/=np.sqrt((ir**2).sum())
    m=1<<int(np.ceil(np.log2(len(x)+n)))
    y=np.fft.irfft(np.fft.rfft(x,m)*np.fft.rfft(ir,m),m)[:len(x)]
    return x*(1-mix)+y*mix*2.2
L=reverb(L,seed=1); R=reverb(R,seed=2)
# fades
fi=int(1.5*SR); L[:fi]*=np.linspace(0,1,fi); R[:fi]*=np.linspace(0,1,fi)
fo=int(4*SR); L[-fo:]*=np.linspace(1,0,fo); R[-fo:]*=np.linspace(1,0,fo)
st=np.stack([L,R],1); st/=np.abs(st).max()*1.12
st=np.tanh(st*1.1)
w=wave.open(sys.argv[2] if len(sys.argv)>2 else 'music.wav','wb'); w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
w.writeframes((st*32767).astype('<i2').tobytes()); w.close()
