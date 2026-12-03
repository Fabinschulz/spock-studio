import type { MessageTree } from '../types';

export const en: MessageTree = {
  shell: {
    home: 'Home',
    project: 'Project',
    work: 'Work',
    management: 'Management',
    connections: 'Connections',
    settings: 'Settings',
    routines: 'Routines',
    runs: 'Runs',
    diagnostics: 'Diagnostics',
    notifications: 'Notifications',
    about: 'About',
    language: 'Language',
    updates: 'Updates'
  },
  language: {
    title: 'Language',
    description: 'Choose the interface language on this computer.',
    uiLabel: 'Interface language',
    agentsLabel: 'Language for agent replies',
    agentsHint: 'Separate from the interface: changing the UI language does not by itself change agent reply language.',
    partialNotice: 'Translation is still partial. Screens without coverage stay in Portuguese.',
    saved: 'Language preference saved.',
    ptBR: 'Portuguese (Brazil)',
    en: 'English'
  },
  routines: {
    title: 'Routines',
    description: 'Build reusable read sequences for project {name}, save them, and run on demand.',
    details:
      'In this release routines only run read or preparation capabilities. Project changes still go through their own screens, with approval.',
    keepOpen: 'With the app closed, intervals and events do not fire. Manual runs remain available.',
    sectionTemplates: '1. Choose a template',
    sectionEditor: '2. Prepare and save',
    sectionRun: '3. Run and follow',
    empty: 'No routines yet',
    emptyHint: 'Use a template above or save the first sequence of steps.',
    save: 'Save routine',
    run: 'Run',
    edit: 'Edit',
    pause: 'Pause',
    activate: 'Enable',
    duplicate: 'Duplicate',
    remove: 'Delete',
    triggerManual: 'Manual run',
    triggerInterval: 'Interval (app open)',
    triggerEvent: 'Internal event (app open)'
  },
  notifications: {
    title: 'Notifications',
    description: 'Choose which operating-system notices Spock Studio may show on this computer.',
    loading: 'Reading preferences…',
    loadError: 'Could not read preferences.',
    saved: 'Preferences saved.',
    saveError: 'Could not save preferences.',
    sectionTitle: 'System notices',
    sectionHint: 'Copy is intentionally generic: nothing from the project leaves for the notification center.',
    approval: 'Pending approval',
    approvalHint: 'When a run waits for your decision and the window is not in view.',
    routineFailed: 'Routine failure',
    routineFailedHint: 'When a routine ends in failure.',
    syncFinished: 'Sync finished',
    syncFinishedHint: 'When an integration sync finishes successfully or partially.',
    on: 'On',
    off: 'Off'
  },
  updates: {
    title: 'Updates',
    description: 'Installed version and a manual check of the release channel. Signed auto-update comes later.',
    current: 'Installed version',
    check: 'Check for updates',
    checking: 'Checking the channel…',
    none: 'No newer release on this channel.',
    newer: 'A newer version is available.',
    integrityTitle: 'Integrity',
    integrity:
      'Verify the SHA256SUMS.txt published with the installer before replacing the current version. Without code signing there is no automatic update yet.'
  }
};
