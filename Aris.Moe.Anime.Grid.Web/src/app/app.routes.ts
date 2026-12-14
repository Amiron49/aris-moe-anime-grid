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
    path: 'practice',
    loadComponent: () => import('./practice/practice-page').then((m) => m.PracticePage),
    title: 'Practice · Anime Grid',
  },
  {
    path: 'leaderboard',
    loadComponent: () => import('./leaderboard/leaderboard-page').then((m) => m.LeaderboardPage),
    title: 'Leaderboard · Anime Grid',
  },
  {
    path: 'votes',
    loadComponent: () => import('./votes/votes-page').then((m) => m.VotesPage),
    title: 'Votes · Anime Grid',
  },
  {
    path: 'account',
    loadComponent: () => import('./account/account-page').then((m) => m.AccountPage),
    title: 'Account · Anime Grid',
  },
  {
    path: 'signin',
    loadComponent: () => import('./account/signin-page').then((m) => m.SignInPage),
    title: 'Sign in · Anime Grid',
  },
  {
    path: 'register',
    loadComponent: () => import('./account/register-page').then((m) => m.RegisterPage),
    title: 'Register · Anime Grid',
  },
  {
    path: 'link/discord',
    loadComponent: () => import('./discord/discord-link-page').then((m) => m.DiscordLinkPage),
    title: 'Link Discord · Anime Grid',
  },
  {
    path: 'admin',
    loadComponent: () => import('./admin/admin-page').then((m) => m.AdminPage),
    title: 'Admin · Anime Grid',
    children: [
      { path: '', loadComponent: () => import('./admin/admin-overview').then((m) => m.AdminOverview) },
      { path: 'puzzles', loadComponent: () => import('./admin/admin-puzzles').then((m) => m.AdminPuzzles) },
      { path: 'special', loadComponent: () => import('./admin/admin-unlisted').then((m) => m.AdminUnlisted) },
      { path: 'anime', loadComponent: () => import('./admin/admin-anime').then((m) => m.AdminAnime) },
      { path: 'players', loadComponent: () => import('./admin/admin-players').then((m) => m.AdminPlayers) },
      { path: 'nerfs', loadComponent: () => import('./admin/admin-nerfs').then((m) => m.AdminNerfs) },
      { path: 'discord', loadComponent: () => import('./admin/admin-discord').then((m) => m.AdminDiscord) },
      { path: 'server', loadComponent: () => import('./admin/admin-server').then((m) => m.AdminServer) },
    ],
  },
  {
    path: 'about',
    loadComponent: () => import('./about/about-page').then((m) => m.AboutPage),
    title: 'About · Anime Grid',
  },
  {
    path: 'imprint',
    loadComponent: () => import('./imprint/imprint-page').then((m) => m.ImprintPage),
    title: 'Impressum · Anime Grid',
  },
  {
    path: 'discord',
    loadComponent: () => import('./discord/discord-page').then((m) => m.DiscordPage),
    title: 'Discord bot · Anime Grid',
  },
  {
    path: 'terms',
    loadComponent: () => import('./terms/terms-page').then((m) => m.TermsPage),
    title: 'Terms · Anime Grid',
  },
  {
    path: 'privacy',
    loadComponent: () => import('./privacy/privacy-page').then((m) => m.PrivacyPage),
    title: 'Privacy · Anime Grid',
  },
  // Special grids and practice grids.
  { path: 'g/:id', component: GamePage, title: 'Special grid · Anime Grid' },
  {
    path: 'r/:id',
    loadComponent: () => import('./shared/shared-result-page').then((m) => m.SharedResultPage),
    title: 'Shared result · Anime Grid',
  },
  { path: '**', redirectTo: '' },
];
