import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'quotes/new' },
  {
    path: 'quotes/new',
    title: 'New quote',
    loadComponent: () => import('./features/quote/quote-form.page').then((m) => m.QuoteFormPage),
  },
  {
    path: 'quotes/:id',
    title: 'Quote',
    loadComponent: () => import('./features/quote/quote-detail.page').then((m) => m.QuoteDetailPage),
  },
  {
    path: 'policies',
    title: 'Search policies',
    loadComponent: () => import('./features/search/search.page').then((m) => m.SearchPage),
  },
  {
    path: 'policies/:policyNumber',
    title: 'Policy',
    loadComponent: () => import('./features/policy/policy.page').then((m) => m.PolicyPage),
  },
  { path: '**', redirectTo: 'quotes/new' },
];
