import styles from './share-cell.module.scss';

/** A parte do total em texto, com uma barra de apoio. Nunca só a barra: quem não a vê ou não distingue cores lê o número. */
export function ShareCell({ percent, label }: { percent: number; label: string }) {
  return (
    <td>
      <div className={styles.share}>
        <span className={styles.track} aria-hidden="true">
          <span className={styles.fill} style={{ width: `${percent}%` }} />
        </span>
        <span className={styles.text}>{label}</span>
      </div>
    </td>
  );
}
