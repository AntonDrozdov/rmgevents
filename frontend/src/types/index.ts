export type PermissionCode =
  | "create_event"
  | "create_guest"
  | "create_group"
  | "approve_guest"
  | "create_user";

export interface LoginRequest {
  login: string;
  password: string;
}

export interface LoginResponse {
  sid: string;
  events: EventOption[];
  mustChangePassword: boolean;
}

export interface EventOption {
  id: number;
  name: string;
  roleName: string;
  eventDate?: string;
  createdAt?: string;
  createdByName?: string;
  logoImageId?: number | null;
  isArchived?: boolean;
}

export interface EventDto {
  id: number;
  name: string;
  description?: string | null;
  eventDate: string;
  createdByName: string;
  logoImageId?: number | null;
  ownerId: number;
  createdAt: string;
  isArchived: boolean;
}

export interface CreateEventRequest {
  name: string;
  eventDate: string;
  logoImageId?: number;
}

export interface UpdateEventRequest {
  name: string;
  description?: string | null;
  eventDate: string;
  logoImageId?: number | null;
}

export interface UpdateEventArchiveStatusRequest {
  isArchived: boolean;
}
export interface TicketTemplateDto { id: number; name: string; backgroundImageId: number; qrX: number; qrY: number; qrSize: number; qrRadius: number; isDefault: boolean; }
export interface TicketTemplateInput { name: string; backgroundImageId: number; qrX: number; qrY: number; qrSize: number; qrRadius: number; }

export interface EventDetailDto {
  id: number;
  name: string;
  description?: string | null;
  eventDate: string;
  createdByName: string;
  logoImageId?: number | null;
  ownerId: number;
  createdAt: string;
  isArchived: boolean;
  currentUserProfile: UserProfileDto;
}

export interface UserProfileDto {
  userId: number;
  login: string;
  name: string;
  surname: string;
  additionalName?: string | null;
  email?: string | null;
  tel?: string | null;
  roleName: string;
  groupId: number;
  permissions: PermissionCode[];
}

export interface GroupDto {
  id: number;
  eventId: number;
  parentGroupId?: number | null;
  name: string;
  quota: number;
  usedQuota: number;
  availableQuota: number;
  children: GroupDto[];
  createdAt: string;
}

export interface CreateGroupRequest {
  name: string;
  quota: number;
  parentGroupId?: number | null;
}

export interface UpdateGroupRequest {
  name: string;
  quota: number;
  parentGroupId?: number | null;
  moveToParent?: boolean;
}

export interface GroupTreeDto {
  id: number;
  name: string;
  quota: number;
  usedQuota: number;
  availableQuota: number;
  children: GroupTreeDto[];
}

export interface OrganizationImportResultDto {
  departmentsCreated: number;
  employeesCreated: number;
  generatedParentsCreated: number;
  rowsProcessed: number;
  warnings: string[];
}

export interface ApplyOriginalStructureResultDto {
  groupsCreated: number;
  groupsReused: number;
  groupsRenamed: number;
  groupsQuotaUpdated: number;
  departmentsProcessed: number;
  warnings: string[];
}

export interface OrganizationEmployeeTreeItemDto {
  id: number;
  departmentId: number;
  fullName: string;
  surname?: string | null;
  name?: string | null;
  additionalName?: string | null;
  position: string;
  sourceRowNumber: number;
}

export interface OrganizationDepartmentTreeItemDto {
  id: number;
  parentId?: number | null;
  name: string;
  isGeneratedFromParentName: boolean;
  employees: OrganizationEmployeeTreeItemDto[];
  children: OrganizationDepartmentTreeItemDto[];
}

export interface OrganizationStructureTreeDto {
  departments: OrganizationDepartmentTreeItemDto[];
  departmentsCount: number;
  employeesCount: number;
  loadedAt?: string | null;
}

export interface ResetGroupsResultDto {
  groupsDeleted: number;
  guestsMoved: number;
  usersMoved: number;
  rootQuota: number;
}

export interface GroupTemplateDto {
  id: number;
  name: string;
  description?: string | null;
  groupsCount: number;
  createdByLogin: string;
  createdAt: string;
}

export interface CreateGroupTemplateRequest {
  name: string;
  description?: string | null;
}

export interface ApplyGroupTemplateResultDto {
  templateId: number;
  templateName: string;
  groupsDeleted: number;
  groupsCreated: number;
  rootGroupId: number;
  rootQuota: number;
  warnings: string[];
}

export interface CategoryDto {
  id: number;
  eventId: number;
  name: string;
  color: string;
  createdAt: string;
}

export interface CreateCategoryRequest {
  name: string;
  color: string;
}

export interface UpdateCategoryRequest extends CreateCategoryRequest {}

export interface TagDto {
  id: number;
  eventId: number;
  name: string;
  color: string;
  createdAt: string;
}

export interface EventLogDto {
  id: number;
  eventId: number;
  userId?: number | null;
  actorName: string;
  actorRoleName?: string | null;
  action: string;
  entityType: string;
  entityId?: number | null;
  title: string;
  description?: string | null;
  createdAt: string;
}

export interface EventLogUserFilterOptionDto {
  userId: number;
  name: string;
}

export interface EventLogFilterOptionsDto {
  users: EventLogUserFilterOptionDto[];
  actions: string[];
  entityTypes: string[];
}

export interface GuestTagDto {
  id: number;
  name: string;
  color: string;
}

export interface CreateTagRequest {
  name: string;
  color: string;
}

export interface UpdateTagRequest extends CreateTagRequest {}

export interface RoleDto {
  id: number;
  name: string;
}

export interface UserDto {
  id: number;
  eventId: number;
  login: string;
  roleId: number;
  roleName?: string | null;
  groupId: number;
  groupName?: string | null;
  organizationEmployeeId?: number | null;
  position?: string | null;
  departmentName?: string | null;
  name: string;
  surname: string;
  additionalName?: string | null;
  email?: string | null;
  tel?: string | null;
  createdByName?: string | null;
  createdByRoleName?: string | null;
  createdAt: string;
}

export interface PasswordSetupDeliveryDto {
  status: "sent" | "failed" | "pending" | "unknown";
  jobId?: number;
  recipientEmail: string;
  message?: string | null;
}

export interface CreateUserResponse {
  user: UserDto;
  accountCreated: boolean;
  passwordSetup?: PasswordSetupDeliveryDto | null;
}

export interface PasswordSetupValidationResponse {
  valid: boolean;
  login?: string | null;
}

export interface UserSearchResultDto {
  id: number;
  loginId: number;
  login: string;
  name: string;
  surname: string;
  additionalName?: string | null;
  email?: string | null;
  tel?: string | null;
  eventName?: string | null;
  roleName?: string | null;
  groupName?: string | null;
  alreadyInEvent: boolean;
}

export interface CreateUserRequest {
  login: string;
  name: string;
  surname: string;
  additionalName?: string;
  email: string;
  tel?: string;
  roleId: number;
  groupId: number;
  organizationEmployeeId?: number | null;
  existingLoginId?: number | null;
}

export interface UpdateUserRequest {
  login: string;
  name: string;
  surname: string;
  additionalName?: string;
  email?: string;
  tel?: string;
  roleId: number;
  groupId: number;
}

export interface GuestNameParts {
  surname: string;
  firstName: string;
  patronymic: string;
}

export interface GuestIdentity extends GuestNameParts {
  email: string;
  phone: string;
}

export interface DirectoryGuest extends GuestNameParts {
  id: number;
  name: string;
  email: string | null;
  phone: string | null;
  alreadyAdded: boolean;
  deletedInCurrentEvent?: boolean;
}

export interface GuestDto extends Partial<GuestNameParts> {
  /** Shared person ID; id below remains the event participation ID. */
  guestId?: number;
  managerApproved?: boolean;
  publicId: string;
  placementId?: number | null;
  placementSeatNumber?: number | null;
  id: number;
  eventId: number;
  groupId: number;
  parentGuestId?: number | null;
  parentGuestName?: string | null;
  parentGuestStatus?: string | null;
  companionCount: number;
  groupName?: string | null;
  categoryId?: number | null;
  categoryName?: string | null;
  categoryColor?: string | null;
  tags: GuestTagDto[];
  name: string;
  email?: string | null;
  phone?: string | null;
  status: "saved" | "on_review" | "admin_review" | "approved" | "invited" | "rejected" | string;
  createdByUserId: number;
  createdByName?: string | null;
  createdByRoleName?: string | null;
  createdAt: string;
  approvedAt?: string | null;
  decisions: GuestDecisionDto[];
  isDeleted: boolean;
  deletedAt?: string | null;
  deletedByUserId?: number | null;
  deletedByName?: string | null;
}

export interface CompanionInput {
  nameParts?: GuestNameParts;
  phone?: string;
  guestId?: number;
  id?: number | null;
  name: string;
  email?: string;
  groupId: number;
  categoryId: number | null;
}

export interface GuestBulkSelectionRequest {
  selectAllMatching: boolean;
  guestIds: number[];
  excludedGuestIds: number[];
  search?: string;
  statuses: string[];
  includeDeleted: boolean;
  categoryIds: number[];
  tagIds: number[];
  groupIds: number[];
  createdByUserIds: number[];
  hasCompanions: boolean;
  includeCompanions?: boolean;
}

export interface GuestBulkActionOptionDto { action: string; label: string; eligibleCount: number; }
export interface GuestBulkSummaryDto { selectedCount: number; actions: GuestBulkActionOptionDto[]; }
export interface GuestBulkSkipReasonDto { reason: string; count: number; }
export interface GuestBulkActionResultDto {
  selectedCount: number;
  changedCount: number;
  skippedCount: number;
  reasons: GuestBulkSkipReasonDto[];
}

export interface PublicGuestDto {
  name: string;
  email?: string | null;
  phone?: string | null;
  groupName?: string | null;
  categoryName?: string | null;
  categoryColor?: string | null;
  tags: GuestTagDto[];
  status: string;
  createdAt: string;
}

export interface PagedResultDto<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface GuestPageDto extends PagedResultDto<GuestDto> {
  companions?: GuestDto[];
}

export interface GuestSearchResultDto {
  id: number;
  name: string;
  email?: string | null;
  phone?: string | null;
  eventName?: string | null;
  groupName?: string | null;
  status: string;
  createdAt: string;
}

export interface GuestDecisionDto {
  fromStatus?: string | null;
  toStatus?: string | null;
  initiatorKind?: string | null;
  id: number;
  actorUserId?: number | null;
  action: "submitted_for_review" | "reviewer_approved" | "admin_approved" | "invited" | "rejected" | "restored_to_saved" | string;
  actorName: string;
  createdAt: string;
}

export interface CreateGuestRequest {
  nameParts?: GuestNameParts;
  guestId?: number;
  placementId?: number | null;
  placementSeatNumber?: number | null;
  name: string;
  email?: string;
  phone?: string;
  groupId: number;
  categoryId?: number | null;
  tagIds?: number[];
}

export interface CreateGuestWithCompanionsRequest extends CreateGuestRequest {
  companions: Omit<CompanionInput, "id">[];
}

export interface CreateGuestWithCompanionsResponse {
  message: string;
  guest: GuestDto;
  companions: GuestDto[];
}

export interface ApproveGuestRequest {
  guestId: number;
  approve: boolean;
}

export interface UpdateGuestRequest extends CreateGuestRequest {}

export interface AuthContextType {
  token: string | null;
  loginName: string | null;
  mustChangePassword: boolean;
  currentUser: UserProfileDto | null;
  currentEvent: EventOption | null;
  events: EventOption[];
  login: (loginName: string, password: string) => Promise<boolean>;
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>;
  logout: () => void;
  selectEvent: (event: EventOption) => Promise<void>;
  addEvent: (event: EventOption) => void;
  updateEvent: (event: EventDto) => void;
  refreshProfile: () => Promise<void>;
}
