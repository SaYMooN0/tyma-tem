import { FreeNavigationIcon, OnlyForwardIcon, TeacherModeIcon } from "$lib/icons/ui";
import { modes } from "$lib/ts/schedule";

export const navigationOptions = [
  { value: "FreeNavigation", label: modes.FreeNavigation, icon: FreeNavigationIcon },
  { value: "OnlyForward", label: modes.OnlyForward, icon: OnlyForwardIcon },
  { value: "SharedAndControlled", label: modes.SharedAndControlled, icon: TeacherModeIcon }
] as const;
