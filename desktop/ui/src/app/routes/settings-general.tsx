import { GeneralPage } from '@/features/settings';
import { tauriEngineClient } from '@/shared/api';
import { paths } from '@/shared/routing';
import { restartOnboarding } from '@/shared/usage-profile';
import { useNavigate } from 'react-router';

export default function SettingsGeneral() {
  const navigate = useNavigate();
  const restart = () => {
    restartOnboarding();
    void navigate(paths.onboarding);
  };
  return <GeneralPage client={tauriEngineClient} onRestartOnboarding={restart} />;
}
