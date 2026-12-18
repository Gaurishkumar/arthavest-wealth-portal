/** The same rules ASP.NET Core Identity enforces (DependencyInjection.cs). The server has the final word. */
export const passwordRules: { text: string; test: (value: string) => boolean }[] = [
  { text: 'At least 12 characters', test: (v) => v.length >= 12 },
  { text: 'An upper-case and a lower-case letter', test: (v) => /[A-Z]/.test(v) && /[a-z]/.test(v) },
  { text: 'A number', test: (v) => /\d/.test(v) },
  { text: 'A symbol, such as # or !', test: (v) => /[^A-Za-z0-9]/.test(v) },
];
