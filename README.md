# Intastellar Shield for Umbraco

Spam protection for Umbraco forms, without puzzles or cookies. The visitor's browser solves a small
proof-of-work task while they fill in the form; on submit it gets a single-use token, which your site
checks with Intastellar before it accepts the submission. Data is stored in the EU.

**[Get free keys](https://inta.dev/account/shield)** · [Intastellar Shield](https://www.intastellar.eu/shield) ·
[Verify API docs](https://inta.dev/docs/shield/v1) · Beta

Two packages, for Umbraco 17 LTS (and 18, 19):

| Package | For |
| --- | --- |
| `Intastellar.Shield.Umbraco` | Custom Razor forms (SurfaceControllers, MVC, API controllers), member login and registration, the backoffice dashboard |
| `Intastellar.Shield.Umbraco.Forms` | An "Intastellar Shield" field for Umbraco Forms (includes the package above) |

## 1. Install and add your keys

```sh
dotnet add package Intastellar.Shield.Umbraco          # or Intastellar.Shield.Umbraco.Forms
```

Get keys free on [inta.dev](https://inta.dev/account/shield) (sign in with GitHub works), or in the Intastellar platform under Intastellar Shield → **Sites & keys**, and list the site's domains there
(subdomains are covered; add `localhost` for local testing). Then in `appsettings.json`:

```json
"IntaShield": {
  "SiteKey": "shk_…"
}
```

Keep the secret out of source control: set it as the environment variable `IntaShield__SecretKey`
(or in user secrets / your host's app settings). Until both keys are set, nothing is checked and every
submission passes.

**Settings → Intastellar Shield** in the backoffice shows whether the keys are set, has a **Test
connection** button, and lists the last 50 checks (no form content, IPs or emails).

### All settings

| Setting | Default | |
| --- | --- | --- |
| `SiteKey`, `SecretKey` | – | Required |
| `CheckContent` | `true` | Send the form's text for the written-content check (sales pitches, SEO offers, fake phone numbers, link stuffing, mass-sent spam). Checked in memory, not stored. Passwords, card numbers, anti-forgery tokens and Umbraco internals are never sent. |
| `UnsureHandling` | `Mark` | Verdict `review` (the checks weren't sure): `Mark` delivers it marked, `Block` rejects it |
| `FailOpen` | `true` | If Intastellar can't be reached (timeout, 5xx, not JSON), let submissions through. `false` rejects them. |
| `ProtectMemberLogin` | `false` | Check Umbraco's member login (`UmbLoginController`) |
| `ProtectMemberRegistration` | `false` | Check Umbraco's member registration (`UmbRegisterController`) |
| `ErrorMessage` | "Your message couldn't be sent. Please try again." | Shown when a submission is rejected |
| `TimeoutSeconds` | `5` | |
| `ScriptUrl`, `VerifyUrl` | Intastellar's | For testing against a local API or a stub |

If the site sends a Content-Security-Policy, allow `https://shield.cdn.intastellar.eu` in both
`script-src` and `connect-src`.

## 2. Custom Razor forms

Register the tag helper once in `Views/_ViewImports.cshtml`:

```cshtml
@addTagHelper *, Intastellar.Shield.Umbraco
```

Put the widget inside the form. It adds the script tag once per page, a hidden token field and a small
"Protected by Intastellar Shield" badge. It prints nothing per visitor, so cached pages are fine.

```cshtml
@using (Html.BeginUmbracoForm<ContactSurfaceController>("Submit"))
{
    <div asp-validation-summary="ModelOnly"></div>
    …
    <inta-shield action="contact" />
    <button type="submit">Send</button>
}
```

Check it on the server with `[ValidateIntaShield]`:

```csharp
[HttpPost]
[ValidateAntiForgeryToken]
[ValidateIntaShield(Action = "contact")]
public IActionResult Submit(ContactModel model)
{
    if (!ModelState.IsValid)
    {
        return CurrentUmbracoPage();   // shows the error in the validation summary
    }
    var shield = HttpContext.GetIntaShieldResult();
    var subject = (shield?.IsUnsure == true ? "[Unsure] " : "") + "Contact form";
    // … send the mail / save the lead
    return RedirectToCurrentUmbracoPage();
}
```

- MVC and SurfaceController actions: a rejected submission adds a model error (key `""`), so the usual
  `ModelState.IsValid` check handles it. Set `RejectWithBadRequest = true` to return 400 instead.
- `[ApiController]` actions: a rejected submission gets a 400 problem response and the action doesn't run.
- `Action` must match the widget's `action`: a token taken from another form is rejected. The action name
  can get its own pass mark under **Scores** in the Shield dashboard.
- `CheckContent = false` on the attribute skips the content check for that action.

Or call the verifier yourself:

```csharp
public class MyController(IIntaShieldVerifier shield) : Controller
{
    public async Task<IActionResult> Post()
    {
        var result = await shield.VerifyAsync(HttpContext, fields: null, expectedAction: "contact");
        if (!result.Accepted) { … }
    }
}
```

`result` has `Accepted` (the decision after your settings), `IsUnsure`, `Verdict` (`pass` / `review` /
`block`), `Score`, `Threshold`, `Reasons` (e.g. `honeypot`, `too-fast`, `sales-pitch`), `ErrorCodes`
and `Action`. A token verifies once; calling `VerifyAsync` twice in one request reuses the first answer.

**Forms sent with JavaScript:** nothing extra is needed when the widget is inside a `<form>` sent through
its submit event, including `fetch` handlers that call `preventDefault()`. Code that sends without a
submit event uses `<inta-shield mode="manual" />` and `const token = await IntaShield.execute(form)`.
JSON endpoints can also take the token in an `X-Inta-Shield-Response` header.

## 3. Member login and registration

Switch them on:

```json
"IntaShield": { "ProtectMemberLogin": true, "ProtectMemberRegistration": true }
```

and add `<inta-shield />` inside your login and registration forms (the views built on
`UmbLoginController` / `UmbRegisterController`). Add the widget first, then switch the setting on,
otherwise members can't log in. A rejected attempt shows the error message in the form's validation
summary (`asp-validation-summary="ModelOnly"` or `"All"`). Login and registration go by the verdict only:
an unsure login isn't "delivered marked"; it passes when siteverify's `success` is true.

## 4. Umbraco Forms

Install `Intastellar.Shield.Umbraco.Forms`, then add the **Intastellar Shield** field to a form (on the
last page of multi-page forms). Field settings:

- **Form name** (optional): sent with the token; a token from another form is rejected.
- **Error message** (optional): instead of the default.
- **Store the outcome** (on by default): the entry gets "Passed (score 0.97)" or
  "Unsure – please check (score 0.48)". Use it in workflow emails with the field's alias, e.g. a subject
  of `{spamCheck}: new enquiry`.

The content check sends the form's fields by alias, without fields marked as sensitive data.

## 5. Email addresses and phone numbers (automatic)

On by default once both keys are set. Every page the site sends is checked for `mailto:` and
`tel:` links and email addresses in the text. They're replaced with encrypted versions that the
Shield script shows to visitors after its bot check, so address scrapers reading the HTML never
see them. Links keep their own text ("Email us"); links and text that showed the address show
"Show email address" / "Show phone number" until it's revealed.

In schema markup (`<script type="application/ld+json">`) the `@` of each email address is written as
the JSON escape `\u0040`: search engines read the same address, scrapers searching the HTML don't.

Left alone: the backoffice, previews, non-HTML responses, compressed responses (put response
compression outside Umbraco, as usual), and addresses in `<head>`, `<script>`, `<style>`,
`<textarea>` and attributes. Each address is encrypted once by Intastellar and cached in memory;
if that fails, pages go out unchanged and it tries again after 10 minutes.

```json
"IntaShield": {
  "ProtectContacts": true,
  "ContactEmailText": "Vis e-mailadresse",
  "ContactPhoneText": "Vis telefonnummer",
  "ContactBadge": true
}
```

Every protected address says so by itself: the Shield symbol while it waits for a click, and
"Protected by Intastellar Shield" on hover. `ContactBadge` also puts the badge at the end of the
page's last `<footer>`; to place it yourself, put `<div class="inta-shield-badge"></div>` in a
template.

## Test keys

For staging and automated tests. They work on any domain, need no account and never show up in the statistics.

| Key | Behaviour |
| --- | --- |
| `shk_test_always_pass` | Site key: every token passes |
| `shk_test_always_block` | Site key: every token fails |
| `shs_test_always_pass` | Secret: every check passes |
| `shs_test_always_fail` | Secret: every check fails |
| `shs_test_token_spent` | Secret: answers `timeout-or-duplicate` |

## Privacy

The widget loads from Intastellar (EU, Frankfurt), sets no cookies and stores nothing on the visitor's
device. The visitor's IP is only kept as a daily-changing hash for rate limiting, deleted after 30 days.
Form text sent for the content check isn't stored (only a similarity fingerprint the text can't be rebuilt
from). Mouse and keyboard use is reduced to counts in the browser. It's designed to work without a cookie
consent; check your own privacy policy.

## Development

```sh
dotnet build                                  # both packages + the test site
dotnet run --project tests/TestSite           # http://localhost:5180, backoffice admin@example.com / TestPassword1234!
cd tests/e2e && npm install && node forms.mjs # real-browser checks (Node 18+); the site must be running
dotnet pack -c Release -o artifacts
```

The test site installs itself (SQLite) and seeds one page with a custom form, member login, member
registration and an Umbraco Forms form. It uses the public test keys. `forms.mjs` switches settings
through `tests/TestSite/appsettings.Local.json` and runs a siteverify stub on port 5181 for the unsure,
outage and fail-closed cases. `SCRIPT_URL=…` tests a local build of the widget, `CHROME=…` reuses an
installed Chromium.
