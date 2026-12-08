# Vidéo promo DanCI — Métré & BOQ

Sources du montage motion design 4K (Remotion).

- `audio/voice_script.json` : texte de la voix off (voix féminine française Piper « siwis », vitesse 1,13).
- `audio/music_gen.py` : musique originale générée (80 BPM, Bm → D A Bm G), `python3 music_gen.py <durée> music.wav`.
- `src/Film.tsx` : les 15 scènes, calées sur la voix. `CONTACT` (en haut du fichier) = texte affiché à la fin.
- `src/data.json` : minutage de la voix et sous-titres.

Les médias (capture `demo.mp4`, images `still_*.png`) vont dans `public/` et ne sont pas versionnés.

Rendu :

```
npm i
npx remotion render src/index.ts DanCI out/video4k.mp4 --scale=2 --muted --crf=16
```

puis mixage : voix + musique (ducking `sidechaincompress`) et `ffmpeg -i video4k.mp4 -i mix.wav -c:v copy -c:a aac`.
