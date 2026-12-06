import type { MarketingContent } from "@/content/marketing/types";
import { DemoTriggerButton } from "./DemoTriggerButton";

export function NextSection({ content }: { content: MarketingContent["next"] }) {
  return (
    <section className="next" id="next">
      <div className="wrap">
        <h2>{content.title}</h2>
        <ol>
          {content.steps.map((step, i) => (
            <li key={step.title}>
              <b>{i + 1}</b>
              <h3>{step.title}</h3>
              <p>{step.description}</p>
            </li>
          ))}
        </ol>
        <DemoTriggerButton
          kind="demo"
          className="btn btn-primary btn-lg"
          label={content.cta}
        />
      </div>
    </section>
  );
}
