// Form builder preview for the Intastellar Shield field: shows the badge visitors see.
import { LitElement, html, css } from "@umbraco-cms/backoffice/external/lit";

export default class IntastellarShieldFieldPreview extends LitElement {
  static properties = { settings: { attribute: false }, prevalues: { attribute: false } };

  render() {
    return html`<div class="badge">
      <uui-icon name="icon-shield"></uui-icon>
      <span>Protected by Intastellar Shield</span>
      <small>No puzzle for visitors; checked when the form is sent.</small>
    </div>`;
  }

  static styles = css`
    .badge { display: inline-flex; align-items: center; gap: 6px; flex-wrap: wrap; padding: 6px 10px;
      border: 1px dashed var(--uui-color-border-emphasis); border-radius: var(--uui-border-radius); font-size: 13px; }
    small { color: var(--uui-color-text-alt); }
  `;
}

customElements.define("intastellar-shield-field-preview", IntastellarShieldFieldPreview);
