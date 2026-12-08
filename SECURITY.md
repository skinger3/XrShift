# Security

XrShift runs on your PC only.

- **No internet.** It sends nothing over the internet. The only downloads are the ones you start yourself: the hand-tracking helper (Google's MediaPipe), and the Parsec monitor driver if you add extra monitors.
- **No admin rights.** It runs as your normal user. Installing the optional monitor driver asks Windows for permission first.
- **Talks to the glasses over their own USB connection only**, to read their motion sensor and camera, ask which mode they're in, and recentre their picture.

If you find a security problem, please report it privately through GitHub's **[Report a vulnerability](https://github.com/skinger3/XrShift/security/advisories/new)** rather than in a public issue. We'll reply as soon as we can.
