import test from "node:test";
import assert from "node:assert/strict";
import { CachedRequest, createGuestPageResources } from "../src/services/guestPageResources.ts";

const deferred = () => {
  let resolve;
  const promise = new Promise((done) => { resolve = done; });
  return { promise, resolve };
};
const parent = (id = 1, count = 1) => ({ id, eventId: 7, companionCount: count, status: "saved", isDeleted: false });
const child = (id = 2, parentId = 1) => ({ ...parent(id, 0), parentGuestId: parentId, parentGuestStatus: "saved" });
function fixture(eventId = "7") {
  const calls = [];
  const source = Object.fromEntries([
    "getGroupTree", "getCategories", "getTags", "getPlacements", "getUsers", "getOrganizationStructureTree",
  ].map((name) => [name, async (...args) => {
    calls.push({ name, args });
    return [];
  }]));
  return { source, calls, resources: createGuestPageResources(source, eventId) };
}

test("opening a guest reuses all five initial lookups and companions from the list response", async () => {
  const { resources, calls } = fixture();
  await Promise.all([resources.lookups(), resources.users.get()]);
  assert.equal(calls.length, 5);
  resources.seedCompanions([parent()], [child()]);
  await resources.lookups();
  assert.deepEqual(resources.getCompanions(parent()), [child()]);
  await resources.lookups();
  assert.deepEqual(resources.getCompanions(parent()), [child()]);
  assert.equal(calls.length, 5, "editing and reopening require no extra requests");
});

test("opening a guest and expanding rows keep reusing list companions after lookup TTL expires", (t) => {
  let now = 1000;
  t.mock.method(Date, "now", () => now);
  const { resources, calls } = fixture();
  resources.seedCompanions([parent()], [child()]);
  now += 600000;
  assert.deepEqual(resources.getCompanions(parent()), [child()]);
  assert.deepEqual(resources.getCompanions(parent()), [child()]);
  assert.equal(calls.length, 0);
});

test("families combine paginated children and extra children once and only for page parents", () => {
  const { resources } = fixture();
  const loaded = resources.seedCompanions([parent(1, 2), child(2)], [child(2), child(3), child(9, 8)]);
  assert.deepEqual(Object.keys(loaded), ["1"]);
  assert.deepEqual(resources.getCompanions(parent(1, 2)).map((guest) => guest.id), [2, 3]);
});

test("changing pages drops off-page families and never fetches missing families separately", () => {
  const { resources, calls } = fixture();
  resources.seedCompanions([parent()], [child()]);
  resources.seedCompanions([parent(8)], [child(9, 8)]);
  assert.throws(() => resources.getCompanions(parent()), /missing from the guest list/);
  assert.deepEqual(resources.getCompanions(parent(8)), [child(9, 8)]);
  assert.equal(calls.length, 0);
});

test("a failed lookup can be retried without reloading successful lookups", async () => {
  const { source, calls } = fixture();
  let attempts = 0;
  source.getTags = async () => { if (++attempts === 1) throw new Error("offline"); return []; };
  const resources = createGuestPageResources(source, "7");
  await assert.rejects(resources.lookups(), /offline/);
  await resources.lookups();
  assert.equal(attempts, 2);
  assert.equal(calls.length, 3, "groups, categories and placements loaded once");
});

test("seat occupancy expires earlier than other lookups", async (t) => {
  let now = 1000;
  t.mock.method(Date, "now", () => now);
  const { resources, calls } = fixture();
  await resources.lookups();
  now += 16000;
  await resources.lookups(false);
  assert.equal(calls.length, 4, "saved guest forms do not need seat occupancy");
  await resources.lookups();
  assert.equal(calls.length, 5);
  assert.equal(calls.at(-1).name, "getPlacements");
  now += 60000;
  await resources.lookups();
  assert.equal(calls.length, 9);
});

test("status changes immediately update cached companions without fetching families again", async () => {
  const { resources, calls } = fixture();
  resources.seedCompanions([parent(1, 2)], [child(2), child(3)]);
  resources.updateGuest({ ...parent(1, 2), status: "rejected" });
  let family = resources.getCompanions(parent(1, 2));
  assert(family.every((guest) => guest.status === "rejected" && guest.parentGuestStatus === "rejected"));
  resources.updateGuest({ ...parent(1, 2), status: "saved" });
  resources.updateGuest({ ...child(2), status: "approved" });
  family = resources.getCompanions(parent(1, 2));
  assert.equal(family[0].status, "approved");
  assert.equal(family[1].status, "rejected");
  assert.equal(family[1].parentGuestStatus, "saved");
  assert.equal(calls.length, 0);
});

test("mutations invalidate groups, occupancy and families while preserving categories and tags", async () => {
  const { resources, calls } = fixture();
  await resources.lookups();
  resources.seedCompanions([parent()], [child()]);
  resources.invalidateGuests();
  assert.throws(() => resources.getCompanions(parent()), /missing from the guest list/);
  await resources.lookups();
  assert.deepEqual(calls.slice(4).map((call) => call.name).sort(), ["getGroupTree", "getPlacements"].sort());
  resources.seedCompanions([parent()], [child()]);
  assert.deepEqual(resources.getCompanions(parent()), [child()]);
});

test("empty and removed companion lists do not trigger a request", async () => {
  const { resources, calls } = fixture();
  resources.seedCompanions([parent()], [child()]);
  resources.seedCompanions([parent(1, 0)], []);
  assert.deepEqual(resources.getCompanions(parent(1, 0)), []);
  assert.equal(calls.length, 0);
});

test("different event or user page instances do not share caches", async () => {
  const { source, calls } = fixture();
  await createGuestPageResources(source, "7").categories.get();
  await createGuestPageResources(source, "8").categories.get();
  await createGuestPageResources(source, "7").categories.get();
  assert.deepEqual(calls.map((call) => call.args[0]), ["7", "8", "7"]);
});

test("a late lookup response cannot overwrite a newer cache value", async () => {
  const request = deferred();
  const cache = new CachedRequest(() => request.promise, 60000);
  const pending = cache.get();
  cache.set("new");
  request.resolve("old");
  await pending;
  assert.equal(await cache.get(), "new");
});

test("invalidation isolates a new request from the previous in-flight request", async () => {
  const first = deferred();
  const second = deferred();
  let count = 0;
  const cache = new CachedRequest(() => (++count === 1 ? first.promise : second.promise), 60000);
  const a = cache.get();
  await Promise.resolve();
  cache.invalidate();
  const b = cache.get();
  await Promise.resolve();
  first.resolve("old");
  await a;
  assert.equal(cache.peek(), undefined);
  assert.equal(cache.get(), b);
  second.resolve("new");
  await b;
  assert.equal(cache.peek(), "new");
});
