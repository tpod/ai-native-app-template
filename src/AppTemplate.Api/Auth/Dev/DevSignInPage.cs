using System.Text.Encodings.Web;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>
/// The dev sign-in form. The Api writes it, not the web app, so the production web bundle holds no trace of it and the
/// web app uses the redirect a real provider needs.
/// </summary>
internal static class DevSignInPage
{
    public const string UsernameField = "username";
    public const string RoleField = "role";
    public const string ReturnUrlField = "returnUrl";

    /// <summary>
    /// The look of the web app, copied by hand because its CSS is not reachable from here: the colours are the tokens in
    /// <c>src/web/src/index.css</c>, the controls those in <c>src/web/src/components/ui</c>. The font comes from the Vite
    /// development server; without it, the page uses the system font.
    /// </summary>
    private const string Css = """
        @font-face {
          font-family: 'Geist Variable';
          font-weight: 100 900;
          font-display: swap;
          src: url('/node_modules/@fontsource-variable/geist/files/geist-latin-wght-normal.woff2') format('woff2');
        }
        :root {
          color-scheme: light;
          --background: oklch(1 0 0);
          --foreground: oklch(0.145 0 0);
          --card: oklch(1 0 0);
          --primary: oklch(0.488 0.243 264.376);
          --primary-foreground: oklch(0.985 0 0);
          --muted-foreground: oklch(0.52 0 0);
          --destructive: oklch(0.495 0.205 27.5);
          --border: oklch(0.922 0 0);
          --input: oklch(0.922 0 0);
          --input-background: transparent;
          --ring: oklch(0.556 0 0);
        }
        :root.dark {
          color-scheme: dark;
          --background: oklch(0.145 0 0);
          --foreground: oklch(0.985 0 0);
          --card: oklch(0.205 0 0);
          --primary: oklch(0.707 0.165 254.624);
          --primary-foreground: oklch(0.205 0 0);
          --muted-foreground: oklch(0.708 0 0);
          --destructive: oklch(0.704 0.191 22.216);
          --border: oklch(1 0 0 / 10%);
          --input: oklch(1 0 0 / 15%);
          --input-background: oklch(1 0 0 / 4.5%);
        }
        *, ::before, ::after { box-sizing: border-box; margin: 0; }
        body {
          display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 1.5rem;
          min-height: 100svh; padding: 1.5rem;
          background: var(--background); color: var(--foreground);
          font: 0.875rem/1.25rem 'Geist Variable', system-ui, sans-serif; -webkit-font-smoothing: antialiased;
        }
        .brand { display: flex; align-items: center; gap: 0.5rem; font-weight: 600; }
        .brand svg { width: 1rem; height: 1rem; color: var(--primary); }
        main {
          display: flex; flex-direction: column; gap: 1rem; width: 100%; max-width: 24rem; padding: 1rem;
          background: var(--card); border-radius: 0.875rem;
          box-shadow: 0 0 0 1px color-mix(in oklab, var(--foreground) 10%, transparent);
        }
        h1 { font-size: 1rem; line-height: 1.375; font-weight: 500; }
        main header p { margin-top: 0.25rem; color: var(--muted-foreground); }
        [role=alert] {
          padding: 0.5rem 0.625rem; border: 1px solid var(--border); border-radius: 0.625rem;
          color: var(--destructive); overflow-wrap: anywhere;
        }
        form { display: flex; flex-direction: column; gap: 1rem; }
        .field { display: flex; flex-direction: column; gap: 0.375rem; }
        .field label, legend { padding: 0; font-weight: 500; line-height: 1; }
        fieldset { min-width: 0; padding: 0; border: 0; }
        .roles { display: flex; flex-wrap: wrap; gap: 0.5rem 1rem; margin-top: 0.625rem; }
        .roles label { display: flex; align-items: center; gap: 0.5rem; }
        input, button { font: inherit; color: inherit; outline: none; }
        input { background: var(--input-background); border: 1px solid var(--input); }
        input[name=username] { width: 100%; height: 2rem; padding: 0.25rem 0.625rem; border-radius: 0.625rem; font-size: 1rem; }
        input[type=checkbox] {
          appearance: none; display: grid; place-content: center; flex: none; width: 1rem; height: 1rem; border-radius: 4px;
        }
        input[type=checkbox]:checked { background: var(--primary); border-color: var(--primary); }
        input[type=checkbox]:checked::before {
          content: ''; width: 0.3rem; height: 0.55rem; margin-top: -0.1rem;
          border: solid var(--primary-foreground); border-width: 0 1.5px 1.5px 0; transform: rotate(45deg);
        }
        button {
          height: 2rem; padding: 0 0.625rem; border: 1px solid transparent; border-radius: 0.625rem;
          background: var(--primary); background-clip: padding-box; color: var(--primary-foreground); font-weight: 500;
        }
        button:hover { background-color: color-mix(in oklab, var(--primary) 80%, transparent); }
        input:focus-visible, button:focus-visible {
          border-color: var(--ring); box-shadow: 0 0 0 3px color-mix(in oklab, var(--ring) 50%, transparent);
        }
        @media (min-width: 48rem) { input[name=username] { font-size: 0.875rem; } }
        @media (forced-colors: active) {
          input[type=checkbox] { appearance: auto; }
          input[type=checkbox]:checked::before { content: none; }
          input:focus-visible, button:focus-visible { outline: 2px solid; }
        }
        """;

    /// <summary>Follows the theme chosen in the web app, which next-themes keeps under <c>theme</c>, or else the system's.</summary>
    private const string ThemeScript = """
        let theme = null
        try { theme = localStorage.getItem('theme') } catch { /* Storage is blocked: follow the system. */ }
        const dark = theme === 'dark' || (theme !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches)
        document.documentElement.classList.toggle('dark', dark)
        """;

    /// <param name="problem">What was wrong with the last attempt, or null.</param>
    public static string Render(string username, IReadOnlyCollection<string?> ticked, string returnUrl, string? problem)
    {
        var roles = string.Join(Environment.NewLine, Enum.GetNames<Role>().Select(r =>
            $"""          <label><input type="checkbox" name="{RoleField}" value="{r}"{(ticked.Contains(r, StringComparer.OrdinalIgnoreCase) ? " checked" : "")}> {r}</label>"""));
        return $"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Dev sign-in · AppTemplate</title>
              <link rel="icon" type="image/svg+xml" href="/favicon.svg">
              <style>
            {Css}
              </style>
              <script>
            {ThemeScript}
              </script>
            </head>
            <body>
              <header class="brand">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z"/><path d="m3.3 7 8.7 5 8.7-5"/><path d="M12 22V12"/></svg>
                AppTemplate
              </header>
              <main>
                <header>
                  <h1>Dev sign-in</h1>
                  <p>No password: development only.</p>
                </header>
                {(problem is null ? "" : $"""<p role="alert">{Encode(problem)}</p>""")}
                <form method="post" action="/api/auth/sign-in">
                  <div class="field">
                    <label for="username">Username</label>
                    <input id="username" name="{UsernameField}" value="{Encode(username)}" autofocus autocomplete="off">
                  </div>
                  <fieldset>
                    <legend>Roles</legend>
                    <div class="roles">
            {roles}
                    </div>
                  </fieldset>
                  <input type="hidden" name="{ReturnUrlField}" value="{Encode(returnUrl)}">
                  <button type="submit">Sign in</button>
                </form>
              </main>
            </body>
            </html>
            """;
    }

    private static string Encode(string value) => HtmlEncoder.Default.Encode(value);
}
