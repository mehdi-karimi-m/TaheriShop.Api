export type User = {
  id: string;
  userName: string;
  firstName: string;
  lastName: string;
  mobileNumber: string;
  landlineNumber?: string;
  address?: string;
  email?: string;
  isActive?: boolean;
  twoFactorEnabled: boolean;
  twoFactorMethod: "Sms" | "Authenticator" | null;
  twoFactorSuspendedUntilUtc: string | null;
  twoFactorSuspendedIndefinitely: boolean;
  roles: string[];
  permissions: string[];
};
export type Captcha = {
  provider: "GoogleRecaptcha" | "InternalImage";
  siteKey?: string;
  action?: string;
  challengeId?: string;
  image?: string;
  expiresAtUtc?: string;
};
export type Challenge = {
  challengeId: string;
  method?: string;
  expiresAtUtc: string;
};
export type LoginResult = Challenge & {
  status: "SignedIn" | "TwoFactorRequired";
};
export type Settings = {
  captchaProvider: string | null;
  twoFactorSuspendedUntilUtc: string | null;
  twoFactorSuspendedIndefinitely: boolean;
};
export type PermissionSettings = {
  roles: string[];
  catalog: string[];
  operatorDefaults: string[];
  overrides: Record<string, boolean>;
};
export type Audit = {
  id: string;
  action: string;
  actorId: string;
  targetUserId?: string;
  details: string;
  createdAtUtc: string;
};
