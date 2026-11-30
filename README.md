# Fibotrail

Fibotrail turns your Immich photo library into a travel journal. It finds your trips in your
photos, maps them, and counts them. It's for people who run Immich on their own server, and it
never changes your library.

| Your trips | One trip | Where you've been |
| --- | --- | --- |
| ![Fibotrail's Trips list on an iPhone, searched for Disneyland, showing trip cards for Strasbourg and Disneyland with their cover photos](docs/knowledge/images/screenshot-trips.webp) | ![A Fibotrail trip page on an iPhone, with the trip's cover photo, dates, and a route map](docs/knowledge/images/screenshot-trip-page.webp) | ![The Fibotrail life map on an iPhone, with the countries visited filled in and totals above it](docs/knowledge/images/screenshot-life-map.webp) |

- **Trips found for you.** Fibotrail groups your photos into trips by place and date. You add or
  ignore each one in the Inbox, and your choices stay through every rescan.
- **A map and numbers for every trip.** Each trip has a route map, its days, photos, and stops,
  and its photos by day. The life map fills in each country you visit, and Insights counts
  countries, continents, and parks such as Disney's.
- **Your library stays yours.** Fibotrail only reads from Immich. Nothing leaves your network
  unless you set `MCP_TOKEN` and connect an AI client, and then it gets only counts, dates, and
  place names, never photos or coordinates.

## Install

You need Immich running in Docker, and Docker on the same host.

1. In Immich, open **Account Settings**, then **API Keys**, and create a key with only these
   permissions: `asset.read`, `asset.view`, `asset.statistics`, and `album.read`.
2. Create a file named `fibotrail.env` that holds one line, `IMMICH_API_KEY=` followed by your key.
   Keep this file private.
3. Run this command in the folder that holds `fibotrail.env`. It assumes the names from Immich's
   own compose file: the network `immich_default` and the container `immich_server`. If yours
   differ, change them. `docker network ls` lists the networks.

   ```bash
   docker run -d --name fibotrail --restart unless-stopped \
     --network immich_default -p 11235:8080 \
     --env-file fibotrail.env -e IMMICH_URL=http://immich_server:2283 \
     -v fibotrail-data:/data \
     --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges:true \
     ghcr.io/bradreimer/fibotrail:latest
   ```

4. On the same computer, open `http://localhost:11235` and set a password.

To use Fibotrail from a phone or another computer, put a reverse proxy with HTTPS in front of port
11235. Sign-in needs HTTPS at any address other than `localhost`.

To stop, start, or remove Fibotrail:

| To | Run |
| --- | --- |
| Stop it | `docker stop fibotrail` |
| Start it again | `docker start fibotrail` |
| Remove it and keep your trips | `docker rm -f fibotrail` |
| Delete your trips and decisions too | `docker volume rm fibotrail-data` |
| Remove the image | `docker image rm ghcr.io/bradreimer/fibotrail:latest` |

Removing Fibotrail doesn't change your Immich library.

## Get started

1. Open **Settings** and choose **Scan now**. The first scan of a large library takes a while, and
   you can use the app while it runs.
2. Open the **Inbox** and confirm your home location. Fibotrail uses it to know when you're away.
3. In the **Inbox**, add or ignore each suggested trip.
4. On an iPhone or iPad, open Fibotrail in Safari, choose **Share**, then **Add to Home Screen**.
   It then opens full screen, like an app.

| Screen | What you do there |
| --- | --- |
| **Trips** | Browse and search your trips. Open one for its route map, numbers, and photos by day |
| **Map** | See every country you've visited, and the routes of your trips |
| **Insights** | See your totals, countries, continents, and collections such as Disney parks |
| **Games** | Play short daily games made from your own trips |
| **Inbox** | Add or ignore suggested trips and new GPS trail files |
| **Settings** | Check the Immich connection, change your home location, scan, and sign out |

Requirements and known limits:

- Fibotrail needs Immich and Docker on amd64 or arm64. It's tested with Immich 3.4. With another
  version, it still runs and shows a warning.
- It's built for Safari on iPhone and iPad and for desktop browsers. The automated checks run in
  Chromium. Other browsers haven't been tested.
- One install has one password and one library. It has no separate user accounts.
- Trips come from your photos' dates and GPS positions. A trip from photos with no position has
  dates and photos but no map.

## Documentation

| If you want to… | Read… |
| --- | --- |
| Install with Docker Compose, configure, back up, update, or reset your password | [Self-hosting](docs/knowledge/self-hosting.md) |
| See every setting | [Configuration](docs/knowledge/self-hosting.md#configuration) |
| Know why each API key permission is needed | [API key permissions](docs/knowledge/self-hosting.md#api-key-permissions) |
| Know what leaves your server, and connect an AI client | [Privacy](docs/knowledge/self-hosting.md#privacy) and the [MCP server spec](docs/specs/mcp-server.md) |
| Add GPS trails from a logger | [GPS trails](docs/knowledge/self-hosting.md#gps-trails-from-a-qstarz-logger) |
| Build from source and run the checks | [Web app development](docs/knowledge/web-app-development.md) and [CONTRIBUTING.md](CONTRIBUTING.md) |
| Understand the design and architecture | [Design and branding](docs/knowledge/design-and-branding.md) and the [decisions](docs/adr/README.md) |
| Contribute a change | [CONTRIBUTING.md](CONTRIBUTING.md) and the [project guidelines](docs/guidelines.md) |
| See what's planned and what's done | [Roadmap](docs/roadmap.md) and [status](docs/status.md) |
| Find any other document | [Documentation map](docs/README.md) |
| Report a bug or ask for a feature | [GitHub Issues](https://github.com/bradreimer/fibotrail/issues) |

## Credits

Fibotrail builds on the work of others:

- [Immich](https://immich.app), by the Immich team, stores the photos that Fibotrail reads.
  Fibotrail isn't affiliated with or endorsed by Immich.
- The base map uses [Natural Earth](https://www.naturalearthdata.com) outlines, which are in the
  public domain.
- Park boundaries © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors.
- Maps are drawn with [MapLibre GL JS](https://maplibre.org). The fonts are Inter and Fraunces.

## License

Fibotrail is licensed under the [MIT License](LICENSE).
