import type { MessageTree } from '../types';

export const en: MessageTree = {
  shell: {
    home: 'Home',
    work: 'Work',
    connections: 'Connections',
    review: 'Review',
    more: 'More',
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
  },
  about: {
    title: 'About',
    description: '{name}: {tagline}.',
    appSection: 'Application',
    appBody: '{name} v{version}. SPOCK stands for {meaning}.',
    noticesTitle: 'Third-party notices',
    noticesDescription:
      'This application includes third-party software. The license texts below are reproduced without changes.',
    loading: 'Reading notices…',
    loadError: 'Could not read third-party notices for this install.',
    emptyHost: 'Third-party notices appear in the installed application.',
    summaryComplete: '{count} third-party components.',
    summaryPartial: '{count} third-party components. Some license texts are still being gathered.',
    summaryWhere: ' Long texts live in the notices/licenses folder inside the install folder.',
    noticesAria: 'Third-party license texts'
  },
  diagnostics: {
    title: 'Diagnostics',
    description:
      'Whether Spock Studio is ready on this computer and, when it is not, what to do. For support, copy the information.',
    supportTitle: 'For support',
    supportDescription:
      'The copied text includes checks, version, and the recent log. It does not include keys, project paths, or what you are working on.',
    copy: 'Copy information',
    copied: 'Information copied.',
    copyFailed: 'Could not copy. Select the text on screen and copy it yourself.',
    checksTitle: 'Checks',
    checksDescription: 'What Spock Studio verifies on this computer and what to do when something is wrong.',
    recheck: 'Check again',
    toolsDisclosure: 'Show each tool',
    toolsHint: 'Spock looks for these command-line tools. It does not check whether any of them is signed in.',
    logTitle: 'Recent log',
    logDescription:
      'Latest lines from the engine and the application. Keys and folder paths are replaced with markers before they appear here.',
    logRefresh: 'Refresh',
    logLoading: 'Reading the log…',
    logError: 'Could not read the log.',
    logEmptyHost: 'Without a local engine there is no log in this preview.',
    logEmpty: 'No lines yet.',
    logSearch: 'Search the log',
    logSearchPlaceholder: 'A piece of the message',
    logFilterAria: 'Filter by source',
    logTruncated: 'Showing the {shown} most recent lines of {total}. Refine the search to see the rest.',
    logNoMatch: 'No lines match the search and the selected source.',
    sourceMotor: 'Engine',
    sourceHost: 'Application',
    checkState: {
      ok: 'OK',
      normal: 'Normal',
      attention: 'Attention',
      problem: 'Problem',
      waiting: 'Waiting'
    }
  },
  errorReporting: {
    title: 'Error reporting',
    description:
      'On by default: Spock Studio sends the maintainers a report for each unexpected error so it can be fixed. You can turn it off anytime.',
    unavailable: 'This Spock Studio build was made without a reporting destination, so nothing is sent.',
    noStorage: 'This computer does not keep app preferences, so your choice cannot be remembered. Reporting stays off.',
    checkbox: 'Send error reports',
    checkboxHint:
      'Applies only on this computer. When you turn it off, the UI and the app stop sending immediately; the engine, the next time you open Spock Studio.',
    applying: 'Applying…',
    disclosure: 'What is sent and what never is',
    sentTitle: 'Sent',
    neverTitle: 'Never sent',
    sent0: 'The error type and message, and the stack where it happened in the application code.',
    sent1: 'Spock Studio version, operating system, and internal browser version.',
    never0:
      'Keys, passwords, and tokens: anything that looks like a secret is replaced with a marker before leaving the computer.',
    never1: 'Folder paths and email addresses, also replaced with markers.',
    never2: 'Project name, text of your requests, and file contents.',
    never3: 'Who you are: no name, network address, or computer name.',
    never4: 'What you clicked or visited on screen before the error, and no screen recording.',
    noticeTitle: 'Anonymous error reports',
    noticeBody:
      'Spock Studio sends the maintainers a report for each unexpected error, without keys, folder paths, project names, or what you ask. You can turn it off anytime.',
    noticeLink: 'See what is sent and turn it off',
    noticeDismiss: 'Got it'
  }
};
