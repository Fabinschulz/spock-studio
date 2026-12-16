import { OnboardingPage } from '@/features/onboarding';
import { tauriEngineClient } from '@/shared/api';

export default function Onboarding() {
  return <OnboardingPage client={tauriEngineClient} />;
}
