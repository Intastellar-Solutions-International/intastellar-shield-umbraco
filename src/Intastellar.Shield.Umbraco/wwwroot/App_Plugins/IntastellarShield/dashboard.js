// Settings → Intastellar Shield. Plain ES module (no build step): the backoffice's import map
// provides Lit and the auth context.
import { LitElement, html, css, nothing } from "@umbraco-cms/backoffice/external/lit";
import { UmbElementMixin } from "@umbraco-cms/backoffice/element-api";
import { UMB_AUTH_CONTEXT } from "@umbraco-cms/backoffice/auth";

const API = "/umbraco/intastellar-shield/api/v1";

// Reason and error codes from siteverify, in words.
const LABELS = {
  "honeypot": "Filled in the hidden field",
  "too-fast": "Sent too fast",
  "no-interaction": "No typing or clicks",
  "hosting-network": "Sent from a hosting network",
  "spam-content": "Spam text",
  "sales-pitch": "Sales pitch",
  "promotes-own-site": "Promotes the sender's site",
  "fake-phone": "Fake phone number",
  "many-links": "Lots of links",
  "known-spam": "Text already marked as spam",
  "mass-sent": "Same text sent to many sites",
  "token-expired": "Token expired",
  "token-reused": "Token used twice",
  "missing-input-response": "No token (posted directly, or the widget is missing from the form)",
  "invalid-input-response": "Invalid token (wrong site key?)",
  "invalid-input-secret": "Wrong secret key",
  "timeout-or-duplicate": "Token expired or already used",
  "low-score": "Low score",
  "service-unavailable": "Intastellar couldn't be reached",
  "not-configured": "Keys not set: not checked",
  "action-mismatch": "Token from another form",
};

export default class IntastellarShieldDashboard extends UmbElementMixin(LitElement) {
  static properties = {
    _status: { state: true },
    _checks: { state: true },
    _test: { state: true },
    _testing: { state: true },
    _error: { state: true },
  };

  #auth;

  constructor() {
    super();
    this._checks = [];
    this.consumeContext(UMB_AUTH_CONTEXT, (auth) => {
      this.#auth = auth;
      this.#load();
    });
  }

  async #request(path, init = {}) {
    const headers = { Accept: "application/json", ...(init.headers ?? {}) };
    const token = await this.#auth?.getLatestToken?.();
    if (token) headers.Authorization = `Bearer ${token}`;
    const res = await fetch(API + path, { credentials: "same-origin", ...init, headers });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.status === 204 ? null : res.json();
  }

  async #load() {
    try {
      const [status, checks] = await Promise.all([this.#request("/status"), this.#request("/recent")]);
      this._status = status;
      this._checks = checks;
      this._error = undefined;
    } catch (e) {
      this._error = `Couldn't load: ${e.message}`;
    }
  }

  async #runTest() {
    this._testing = true;
    try {
      this._test = await this.#request("/test", { method: "POST" });
    } catch (e) {
      this._test = { ok: false, message: e.message };
    }
    this._testing = false;
  }

  async #clear() {
    await this.#request("/recent", { method: "DELETE" });
    this._checks = [];
  }

  #label(code) {
    if (code.startsWith("g:")) return "Spam wording";
    if (code.startsWith("b:")) return null; // behaviour signals are observe-only
    return LABELS[code] ?? code;
  }

  #yesNo(on) {
    return on ? html`<uui-tag color="positive" look="secondary">On</uui-tag>` : html`<uui-tag look="secondary">Off</uui-tag>`;
  }

  render() {
    if (this._error) return html`<uui-box><p>${this._error}</p></uui-box>`;
    const s = this._status;
    if (!s) return html`<uui-loader></uui-loader>`;
    return html`
      <div class="grid">
        <uui-box headline="Keys">
          ${s.configured
            ? html`<p><uui-tag color="positive">Ready</uui-tag> Forms with the widget are checked.</p>`
            : html`<p><uui-tag color="warning">Not set up</uui-tag> Until both keys are set, nothing is checked and every submission passes.</p>`}
          <dl>
            <dt>Site key</dt>
            <dd>
              ${s.siteKey ? html`<code>${s.siteKey}</code>` : "–"}
              ${s.siteKey && !s.siteKeyValid ? html`<uui-tag color="danger" look="secondary">Doesn't look like shk_ + 32 characters</uui-tag>` : nothing}
            </dd>
            <dt>Secret key</dt>
            <dd>${s.secretHint ? html`<code>${s.secretHint}</code>` : "–"}</dd>
          </dl>
          <uui-button look="primary" ?disabled=${!s.secretHint} .state=${this._testing ? "waiting" : undefined} @click=${this.#runTest}>Test connection</uui-button>
          ${this._test
            ? html`<p class=${this._test.ok ? "ok" : "bad"}>${this._test.message}</p>`
            : nothing}
          <p class="hint">
            Keys are set in <code>appsettings.json</code> under <code>${s.configurationSection}</code>, the secret
            preferably as the environment variable <code>${s.configurationSection}__SecretKey</code>. Get them under
            ${s.productName} → Sites & keys, and list this site's domain there (subdomains are covered; add
            <code>localhost</code> for local testing).
          </p>
        </uui-box>

        <uui-box headline="Settings">
          <dl>
            <dt>Check the written message</dt><dd>${this.#yesNo(s.checkContent)}</dd>
            <dt>If Intastellar can't be reached</dt><dd>${s.failOpen ? "Let submissions through" : "Block them"}</dd>
            <dt>Unsure messages</dt><dd>${s.unsureHandling === "Block" ? "Block them" : "Deliver them, marked"}</dd>
            <dt>Member login</dt><dd>${this.#yesNo(s.protectMemberLogin)}</dd>
            <dt>Member registration</dt><dd>${this.#yesNo(s.protectMemberRegistration)}</dd>
            ${s.customVerifyUrl ? html`<dt>Verify URL</dt><dd><code>${s.customVerifyUrl}</code></dd>` : nothing}
          </dl>
          <p class="hint">Change these in <code>appsettings.json</code> (<code>${s.configurationSection}</code> section).</p>
        </uui-box>

        <uui-box headline="Recent checks" class="wide">
          <div slot="header-actions">
            <uui-button look="secondary" compact href=${s.dashboardUrl} target="_blank" rel="noopener">Mark spam / not spam in ${s.productName}</uui-button>
            <uui-button look="secondary" compact ?disabled=${!this._checks.length} @click=${this.#clear}>Clear</uui-button>
          </div>
          ${this._checks.length
            ? html`<uui-table>
                <uui-table-head>
                  <uui-table-head-cell>Time</uui-table-head-cell>
                  <uui-table-head-cell>Form</uui-table-head-cell>
                  <uui-table-head-cell>Result</uui-table-head-cell>
                  <uui-table-head-cell>Score</uui-table-head-cell>
                  <uui-table-head-cell>Why</uui-table-head-cell>
                </uui-table-head>
                ${this._checks.map((c) => html`<uui-table-row>
                  <uui-table-cell>${new Date(c.time).toLocaleString()}</uui-table-cell>
                  <uui-table-cell>${c.form}</uui-table-cell>
                  <uui-table-cell>${!c.accepted
                    ? html`<uui-tag color="danger">Blocked</uui-tag>`
                    : c.verdict === "review"
                      ? html`<uui-tag color="warning">Unsure</uui-tag>`
                      : html`<uui-tag color="positive">Passed</uui-tag>`}</uui-table-cell>
                  <uui-table-cell>${c.score == null ? "–" : c.score.toFixed(2)}</uui-table-cell>
                  <uui-table-cell>${[...c.reasons, ...c.errorCodes].map((r) => this.#label(r)).filter(Boolean).join(", ") || "–"}</uui-table-cell>
                </uui-table-row>`)}
              </uui-table>`
            : html`<p>No checks yet. They show up here after the first form submission (no form content, IPs or emails are kept).</p>`}
        </uui-box>
      </div>
    `;
  }

  static styles = css`
    :host { display: block; padding: var(--uui-size-layout-1); }
    .grid { display: grid; gap: var(--uui-size-layout-1); grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); }
    .wide { grid-column: 1 / -1; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: var(--uui-size-space-3) var(--uui-size-space-5); margin: 0 0 var(--uui-size-space-5); }
    dt { font-weight: bold; }
    dd { margin: 0; display: flex; gap: var(--uui-size-space-3); align-items: center; flex-wrap: wrap; }
    dd code { overflow-wrap: anywhere; }
    .hint { color: var(--uui-color-text-alt); font-size: var(--uui-type-small-size); }
    .ok { color: var(--uui-color-positive-standalone); }
    .bad { color: var(--uui-color-danger-standalone); }
    [slot="header-actions"] { display: flex; gap: var(--uui-size-space-3); }
  `;
}

customElements.define("intastellar-shield-dashboard", IntastellarShieldDashboard);
