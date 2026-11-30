import type { CategoryDto, GroupTreeDto, GuestDto, OrganizationStructureTreeDto, TagDto, UserDto } from "../types";
import type { Placement } from "../types/placements";

// Page-scoped cache. Pending requests are shared; invalidated responses cannot refill it.
export class CachedRequest<T> {
  private value?: { data: T; expiresAt: number };
  private pending?: Promise<T>;
  private version = 0;
  private load: () => Promise<T>;
  private ttl: number;

  constructor(load: () => Promise<T>, ttl: number) {
    this.load = load;
    this.ttl = ttl;
  }

  peek(): T | undefined {
    return this.value && this.value.expiresAt > Date.now() ? this.value.data : undefined;
  }

  get(): Promise<T> {
    const cached = this.peek();
    if (cached !== undefined) return Promise.resolve(cached);
    if (this.pending) return this.pending;
    const version = this.version;
    const pending = Promise.resolve().then(this.load).then((data) => {
      if (version === this.version) this.value = { data, expiresAt: Date.now() + this.ttl };
      return data;
    }).finally(() => {
      if (this.pending === pending) this.pending = undefined;
    });
    this.pending = pending;
    return pending;
  }

  set(data: T): void {
    this.invalidate();
    this.value = { data, expiresAt: Date.now() + this.ttl };
  }

  invalidate(): void {
    this.version++;
    this.value = undefined;
    this.pending = undefined;
  }
}

interface GuestPageSource {
  getGroupTree(eventId: string): Promise<GroupTreeDto[]>;
  getCategories(eventId: string): Promise<CategoryDto[]>;
  getTags(eventId: string): Promise<TagDto[]>;
  getPlacements(eventId: string): Promise<Placement[]>;
  getUsers(eventId: string): Promise<UserDto[]>;
  getOrganizationStructureTree(eventId: string): Promise<OrganizationStructureTreeDto>;
}

export function updateGuestList(guests: GuestDto[], updatedGuest: GuestDto): GuestDto[] {
  return guests.map((guest) => {
    if (guest.id === updatedGuest.id) return updatedGuest;
    if (guest.parentGuestId === updatedGuest.id) return {
      ...guest,
      parentGuestStatus: updatedGuest.status,
      status: updatedGuest.status === "rejected" ? "rejected" : guest.status,
    };
    return guest;
  });
}

export function createGuestPageResources(source: GuestPageSource, eventId: string) {
  const ttl = 60_000;
  const groups = new CachedRequest(() => source.getGroupTree(eventId), ttl);
  const categories = new CachedRequest(() => source.getCategories(eventId), ttl);
  const tags = new CachedRequest(() => source.getTags(eventId), ttl);
  const placements = new CachedRequest(() => source.getPlacements(eventId), 15_000);
  const users = new CachedRequest(() => source.getUsers(eventId), ttl);
  const organization = new CachedRequest(() => source.getOrganizationStructureTree(eventId), ttl);
  // Families belong to the current list response and do not expire independently.
  let companions: Record<number, GuestDto[]> = {};

  return {
    groups, categories, tags, placements, users, organization,
    getCompanions(guest: GuestDto): GuestDto[] {
      const family = companions[guest.id];
      if (!family && guest.companionCount > 0) throw new Error("Companions missing from the guest list response");
      return family ?? [];
    },
    async lookups(includePlacements = true) {
      const [groupTree, categoryList, tagList, placementList] = await Promise.all([
        groups.get(), categories.get(), tags.get(), includePlacements ? placements.get() : Promise.resolve(undefined),
      ]);
      return { groupTree, categoryList, tagList, placementList };
    },
    seedCompanions(parents: GuestDto[], children: GuestDto[]) {
      const currentParents = parents.filter((guest) => !guest.parentGuestId && !guest.isDeleted);
      const parentIds = new Set(currentParents.map((guest) => guest.id));
      const byParent = new Map<number, GuestDto[]>();
      const seen = new Set<number>();
      [...parents, ...children].forEach((child) => {
        if (child.parentGuestId == null || child.isDeleted || !parentIds.has(child.parentGuestId) || seen.has(child.id)) return;
        seen.add(child.id);
        const family = byParent.get(child.parentGuestId) ?? [];
        family.push(child);
        byParent.set(child.parentGuestId, family);
      });
      const loaded: Record<number, GuestDto[]> = {};
      currentParents.forEach((parent) => {
        const family = byParent.get(parent.id) ?? [];
        loaded[parent.id] = family;
      });
      companions = loaded;
      return loaded;
    },
    updateGuest(updatedGuest: GuestDto) {
      companions = Object.fromEntries(Object.entries(companions)
        .map(([parentId, family]) => [parentId, updateGuestList(family, updatedGuest)]));
      groups.invalidate();
      placements.invalidate();
    },
    invalidateGuests() {
      companions = {};
      groups.invalidate();
      placements.invalidate();
    },
  };
}
