import React from 'react';
import {Composition} from 'remotion';
import {Film} from './Film';
import data from './data.json';

export const FPS = 30;

export const Root: React.FC = () => (
  <Composition
    id="DanCI"
    component={Film}
    durationInFrames={Math.round(data.total * FPS)}
    fps={FPS}
    width={1920}
    height={1080}
  />
);
