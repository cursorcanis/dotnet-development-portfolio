# 0003 – Symmetric JWT with rotating refresh tokens

**Status:** Accepted (for the demo; see "Production" below)

## Context
Four services must validate the same user's identity without calling Identity on every request. Browsers need
sessions longer than a short access-token lifetime. The system also offers GitHub sign-in.

## Decision
- **Access tokens:** JWTs signed with HS256, with a 15-minute lifetime. They carry `sub`, `email`, `name` and `role` claims and are validated locally by each service through `AddShipTrackJwtAuthentication`.
- **Refresh tokens:** opaque 512-bit random values, stored **only as SHA-256 hashes**, rotated on every use and valid for 7 days.
  - Presenting an already-rotated token revokes all of that user's sessions, which detects token theft.
- **Brute-force protection:** credential endpoints are rate-limited per IP, and ASP.NET Identity lockout applies after 5 failures.
- **GitHub OAuth:** the external login lands in a short-lived cookie and is exchanged for ShipTrack tokens.
  - The tokens return to the SPA in the **URL fragment**, which is never sent to servers or written to logs.
  - The return URL is checked against an allow-list, which prevents open redirects.

## Production
- Switch to **RS256/ES256 with a JWKS endpoint**. Validators then hold only public keys, and the key can be rotated without redeploying every service.
- Keep the private key in Azure Key Vault.
- Consider HttpOnly refresh-token cookies, or a backend-for-frontend, instead of `localStorage`.
