# HIBP Top-10,000 Breached Passwords — Dataset Provenance

- **Upstream Corpus:** Have I Been Pwned (HIBP) Pwned Passwords v3 Range API (`https://api.pwnedpasswords.com/range/{00000..FFFFF}`, SHA-1)
- **Immutable Release Source:** `tomlawesome/gauntlet`
  - **Release Tag:** `pwned-top10k-2026.12.02`
  - **Tag Commit:** `d32c1fc39fde8a3692ca3a8ae894f198c5ea5efb`
  - **Download URL:** `https://github.com/tomlawesome/gauntlet/releases/download/pwned-top10k-2026.12.02/top10k.txt`
  - **Release Built Timestamp:** `2026-12-02T04:16:40Z`
  - **Retrieval Date (UTC):** `2026-12-10`
- **Cryptographic Verification:**
  - **Downloaded `top10k.txt` SHA-256:** `8d26b820685f3f2da78ffef5dd22d2647ecf678e2266c62307b6765ef26fdf8a` (verified exact match)
  - **Ed25519 Signature (`top10k.txt.sig`):** Verified `VALID` against committed public key `blocklist/keys/pwlist-2026.pub` at tag `pwned-top10k-2026.12.02` (Key ID: `ef040cd633cd6fcc`)
  - **Embedded `hibp-top-10000-sha1.txt` SHA-256 (header comments stripped):** `f5400c5fb8270bc544ba90a41a4b3126a47ecf678e2266c62307b6765ef26fdf8a`
  - **Embedded Format & Integrity:** Exactly `10,000` unique 40-character uppercase hexadecimal SHA-1 hashes; zero plaintext passwords or counts.
- **Source Extraction Algorithm (`cmd/pwlist/build.go`):**
  - Walks all `1,048,576` 5-hex-digit SHA-1 prefixes of the HIBP Pwned Passwords range API (`2,069,122,308` total hashes scanned; minimum 10,000th prevalence count `96,186`).
  - Uses a deterministic 10,000-entry min-heap ordered by `(count desc, hash asc)` and emits the winning 10,000 SHA-1 hashes sorted ascending.
- **Licensing & Usage Terms:**
  - **Upstream HIBP Pwned Passwords:** No licensing or attribution requirements; attribution is voluntary (`https://haveibeenpwned.com/API/v3#License`).
  - **Release Repository (`tomlawesome/gauntlet`):** `Apache-2.0`.
- **Known Limitation:**
  - Source algorithm, SHA-256 checksum, Ed25519 signature, and sample breached hashes (`123456`, `password`) were independently verified, but the full `1,048,576`-request (~20–40 GB) HIBP crawl was **not** independently re-executed.
- **Cryptographic Note:**
  - SHA-1 is used **exclusively** for offline lookup against this HIBP SHA-1 index. User password storage in Bonyan continues to use Argon2id (`Argon2idPasswordHasher`).

