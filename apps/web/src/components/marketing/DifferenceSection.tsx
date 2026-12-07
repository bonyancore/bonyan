import type { MarketingContent } from "@/content/marketing/types";

export function DifferenceSection({
  content,
  brand,
  statusLabels,
}: {
  content: MarketingContent["difference"];
  brand: string;
  statusLabels: MarketingContent["statusLabels"];
}) {
  return (
    <section className="diff" id="difference">
      <div className="wrap">
        <h2>{content.title}</h2>
        <p className="chain-key">
          {content.chainKeyPrefix}
          {content.chain.join(content.chainKeySeparator)}.
        </p>

        <div className="chain-scroll">
          <div className="chain">
            <div className="chain-row chain-head">
              <span />
              {content.chain.map((c) => (
                <span key={c}>{c}</span>
              ))}
            </div>

            {content.categories.map((cat) => (
              <div key={cat.name} className="chain-row">
                <div>
                  <strong>{cat.name}</strong>
                  <p>{cat.description}</p>
                </div>
                {cat.values.map((v, i) => (
                  <i key={content.chain[i]} className={`v${v}`} title={content.chain[i]}>
                    <span className="sr">
                      {content.chain[i]}: {content.focusLevels[v]}
                    </span>
                  </i>
                ))}
              </div>
            ))}

            <div className="chain-row chain-us">
              <div>
                <strong>{brand}</strong>
                <p>{content.us.description}</p>
              </div>
              {content.us.statuses.map((st, i) => (
                <i key={content.chain[i]} className={`u-${st}`}>
                  <span className="sr">
                    {content.chain[i]}: {statusLabels[st]}
                  </span>
                </i>
              ))}
            </div>
          </div>
        </div>

        <ul className="legend">
          <li>
            <i className="v2" aria-hidden="true" />
            {content.legend.core}
          </li>
          <li>
            <i className="v1" aria-hidden="true" />
            {content.legend.partial}
          </li>
          <li>
            <i className="v0" aria-hidden="true" />
            {content.legend.none}
          </li>
        </ul>
        <p className="fine">{content.footnote}</p>

        <div className="egypt">
          {content.egypt.map((card) => (
            <div key={card.title}>
              <h3>{card.title}</h3>
              <p>{card.body}</p>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}
