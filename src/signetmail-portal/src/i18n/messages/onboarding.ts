/** Vpis nove organizacije (SaaS) in administratorsko soglasje. */
export const en = {
  "onboarding.title": "Welcome to SignetMail",
  "onboarding.body": "Your Microsoft 365 organization isn't set up yet. Register it to start managing e-mail signatures. You will become its Owner.",
  "onboarding.company": "Company name",
  "onboarding.register": "Register organization",
  "onboarding.registering": "Registering…",
  "onboarding.consent.title": "One more step: allow SignetMail to read your directory",
  "onboarding.consent.body": "A Global Administrator of your Microsoft 365 must approve read-only access to user profiles (name, job title, phone, department) so signatures can be filled in. SignetMail never reads mail.",
  "onboarding.consent.button": "Grant admin consent",
  "onboarding.consent.ok": "Consent received. The directory is being loaded.",
  "onboarding.consent.denied": "Consent was not granted. Signatures need directory access; try again.",
  "onboarding.consent.invalid": "The consent link has expired. Start again.",
} as const;

export const sl: Record<keyof typeof en, string> = {
  "onboarding.title": "Dobrodošli v SignetMail",
  "onboarding.body": "Vaša organizacija v Microsoft 365 še ni vpisana. Vpišite jo in začnite upravljati e-poštne podpise. Postali boste njen Lastnik.",
  "onboarding.company": "Ime podjetja",
  "onboarding.register": "Vpiši organizacijo",
  "onboarding.registering": "Vpisujem …",
  "onboarding.consent.title": "Še en korak: dovolite SignetMail branje imenika",
  "onboarding.consent.body": "Globalni skrbnik vašega Microsoft 365 mora odobriti dostop samo za branje profilov uporabnikov (ime, delovno mesto, telefon, oddelek), da se podpisi lahko izpolnijo. SignetMail nikoli ne bere pošte.",
  "onboarding.consent.button": "Odobri kot skrbnik",
  "onboarding.consent.ok": "Soglasje prejeto. Imenik se nalaga.",
  "onboarding.consent.denied": "Soglasje ni bilo dano. Podpisi potrebujejo dostop do imenika; poskusite znova.",
  "onboarding.consent.invalid": "Povezava za soglasje je potekla. Začnite znova.",
};
