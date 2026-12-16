import { GeneralPage } from '@/features/settings';
import { tauriEngineClient } from '@/shared/api';
import { paths } from '@/shared/routing';
import { useNavigate } from 'react-router';

export default function SettingsGeneral() {
  const navigate = useNavigate();
  return <GeneralPage client={tauriEngineClient} onGuidedSetup={() => void navigate(paths.onboarding)} />;
}
