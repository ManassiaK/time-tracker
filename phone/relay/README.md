# The relay: putting it online, and looking after it

The relay is one small Cloudflare Worker (`worker.js`) with one D1 database. It keeps the sealed copies PCs send and
hands them to phones; it cannot read them. What it answers is in `docs/phone/PROTOCOL.md`, section 4.

**It is online since 25 December 2026: https://time-tracker-relay.quiet-harbor-relay.workers.dev.** What follows is how that
was done, for looking it up or doing it again. It is done **once**, in the browser, in about ten minutes. Nothing has to be
installed on the PC. The names are the dashboard's of that day; it changes. The free plan is enough: don't choose a paid one.

## Putting it online

**1. The address, which is final.** It will be `https://time-tracker-relay.<your subdomain>.workers.dev`. It is public,
and every published exe carries it: changed later, it cuts off every installed copy until that copy updates.
- Sign up or in at `dash.cloudflare.com`.
- Open **Workers & Pages** and look for **Subdomain** on the right. Click the pencil and pick a word that says nothing about
  you. **Cloudflare has already filled one in, made from your email address**: change it before the first deploy.
- The first half, `time-tracker-relay`, is the `name` in `wrangler.jsonc`. If you want another one, say so before step 3.

**2. The database.**
- Open **D1 SQLite Database**, choose **Create Database**, name it `time-tracker-relay`, leave the rest as it is.
- On the new database's page, copy its **id** (`xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`) and give it to Claude. It is an
  identifier, not a secret. A session writes it into `wrangler.jsonc` as `database_id` and pushes that to `main`.
- **Wait until that is on `main`.** Step 3 reads the file from there. Without the id Cloudflare would make a second
  database by itself, and nothing in this repository would say which one is in use.

**3. The Worker, from this repository.**
- **Workers & Pages** > **Create application** > **Connect GitHub**. When GitHub asks what Cloudflare may see, choose **Only
  select repositories** and this one. If it got all of them: GitHub > Settings > Applications > Cloudflare Workers and Pages.
- Before **Deploy**, set (the root directory is **Path** under **Advanced settings**):

  | Setting | Value |
  |---|---|
  | Name of the project or Worker | `time-tracker-relay` (the build fails when it is not the `name` in `wrangler.jsonc`) |
  | Root directory | `phone/relay` |
  | Build command | empty |
  | Deploy command | `npx wrangler@4.177.0 deploy` (the version it was tested with) |
  | Production branch | `main` |
  | Enable Preview builds | off |
  | API token | leave it: Cloudflare makes one for its own builds. It may edit every Worker and database of the account, so keep nothing else in that account. |

- Then, in the Worker: **Settings** > **Builds** > **Build watch paths**, include `phone/relay/*` instead of `*`, **Save**. From
  then on only a change in this folder deploys it, not every push. **So a push to `main` that touches it is live a minute later.**

**4. Is it there?** Open `https://time-tracker-relay.<your subdomain>.workers.dev/v1/`. It must say `{"ok":true}`. The
tables make themselves at the first real request; `schema.sql` is only for reading.

**5. Its logs stay off.** `wrangler.jsonc` switches them off; look once that Logs, Traces and Issues are off in the Worker's
**Settings** > **Observability**. **Never open the live logs, and never run `wrangler tail` on it**: they would show where feeds are.

**6. Tell Claude the address.** A session first tries the exe's own way of asking against it. Only then does the address go
into the page, and last into the exe (`docs/phone/PLAN-COMPANION.md`, step 7).

## The two switches

In the Worker: **Settings** > **Variables and Secrets** > **Add**, type **Text**, then **Deploy**. Without that last
click nothing changes. To undo, remove the variable and deploy again. A later deploy from the repository leaves them alone.

| Variable | Value | What happens |
|---|---|---|
| `OFF` | `1` | Everything is answered with "not now". PCs show a problem, phones their last numbers. Nothing is lost. |
| `OPEN` | `0` | No new PCs. Those that are there go on. |

A limit can be changed the same way, by its name in the first lines of `worker.js` (`NEW`, `CODES`, `LIVE_FEEDS`, …) and a
number. Never add one called `NOW`: it is for tests, and stops the relay's clock.

## What to watch

| Where | Number | The free plan's end |
|---|---|---|
| the Worker's **Metrics** | requests a day | 100,000 |
| the database's **Metrics**, **Row Metrics** | rows written a day | 100,000 |
| the same | rows read a day | 5,000,000 |
| the database's page | its size | 500 MB |

The days end at midnight UTC. In normal use a PC makes about 130 uploads a day at three rows each, so the free plan
carries roughly 200 PCs. **The relay's limits bound what it stores. They do not keep it reachable**: anyone can use up the
day's requests, since a refused one counts too.

**When the requests or the rows run out**, every PC shows a problem and every phone its last numbers until midnight UTC,
then all goes on by itself. If it keeps happening: a domain of your own in front of the Worker with a rate-limit rule, or
the paid plan.

**When somebody uses up the relay's own limits** (nobody can pair, or no new PC can start, though the numbers above are
low), it is over the next day at the latest, unless they took the 500 places. Then:
1. Set `OPEN` to `0`, so that it stops growing.
2. Look at the feeds, newest first, in the database's **Console**. Feeds made in one burst that hold next to nothing are
   the ones; there is no other way to tell them from real ones. The times are Unix seconds.

   ```sql
   SELECT id, made, datetime(made, 'unixepoch') AS made_utc, written, blobs, bytes FROM feeds WHERE dead = 0 ORDER BY made DESC LIMIT 200;
   ```

3. Delete those of the burst, with its first and its last `made` in place of the two numbers. The blobs go first:

   ```sql
   DELETE FROM blobs WHERE feed IN (SELECT id FROM feeds WHERE dead = 0 AND made BETWEEN 1798000000 AND 1798003600);
   ```

   ```sql
   DELETE FROM feeds WHERE dead = 0 AND made BETWEEN 1798000000 AND 1798003600;
   ```

4. Remove `OPEN`. If a real PC was among them, it sends everything again by itself, and its phones go on.

## What you see when you run it, and what you don't

You are the one person who could look, so this belongs in what you tell friends who use it.

- **Never what is in the copies.** You cannot read one, change one or swap one for another. You could hold updates back or
  hand out an old one again; to a phone that looks like a PC that is switched off.
- You can see ids, which months exist, how big the pieces are and when they arrive: so when a PC is in use, and when its
  state changed. Cloudflare sees the network address of the PC at every upload and of the phone at every read: so roughly
  where each is, and when the phone's owner looks. There are no accounts.
- **To count new PCs and codes per address, the relay keeps a scrambled form of the address for a day.** That is
  scrambling, not secrecy: the day's salt lies beside it, and whoever runs the relay could undo it.
- **For the ten minutes of a pairing it holds that PC's key, sealed with the code on the PC's screen.** Without the code it
  is of no use. With it, it is the key: don't let friends send you pictures of a code.
- Cloudflare keeps deleted rows restorable for some days (7 on the free plan): a deleted copy, and a pairing's sealed key,
  are gone for good only after that.
