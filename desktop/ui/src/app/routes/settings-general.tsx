import { GeneralPage } from '@/features/settings';
import { tauriEngineClient } from '@/shared/api';

export default function SettingsGeneral() {
  return <GeneralPage client={tauriEngineClient} />;
}
