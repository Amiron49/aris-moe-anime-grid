import { Routes } from '@angular/router';
import { GamePage } from './grid/game-page';

export const routes: Routes = [
  { path: '', component: GamePage, title: 'Anime Grid' },
  { path: '**', redirectTo: '' },
];
