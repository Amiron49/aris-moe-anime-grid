import { Routes } from '@angular/router';
import { GamePage } from './grid/game-page';

export const routes: Routes = [
  { path: '', component: GamePage, title: 'Anime Grid' },
  {
    path: 'stats',
    loadComponent: () => import('./stats/stats-page').then((m) => m.StatsPage),
    title: 'Your stats · Anime Grid',
  },
  {
    path: 'archive',
    loadComponent: () => import('./archive/archive-page').then((m) => m.ArchivePage),
    title: 'Archive · Anime Grid',
  },
  {
    path: 'leaderboard',
    loadComponent: () => import('./leaderboard/leaderboard-page').then((m) => m.LeaderboardPage),
    title: 'Leaderboard · Anime Grid',
  },
  {
    path: 'account',
    loadComponent: () => import('./account/account-page').then((m) => m.AccountPage),
    title: 'Account · Anime Grid',
  },
  {
    path: 'link/discord',
    loadComponent: () => import('./discord/discord-link-page').then((m) => m.DiscordLinkPage),
    title: 'Link Discord · Anime Grid',
  },
  {
    path: 'privacy',
    loadComponent: () => import('./privacy/privacy-page').then((m) => m.PrivacyPage),
    title: 'Privacy · Anime Grid',
  },
  { path: '**', redirectTo: '' },
];
