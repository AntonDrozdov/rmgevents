import React from "react";

export const InvitationHeading: React.FC<{ text: string; eventName: string; fontSize: number; textColor: string; asHeading?: boolean }> = ({ text, eventName, fontSize, textColor, asHeading = false }) => {
  const IntroductionTag = asHeading ? "h1" : "div";
  const eventMarker = text.indexOf("{eventName}");
  const introduction = (eventMarker < 0 ? text : text.slice(0, eventMarker)).replace(/[\s«“"]+$/u, "");
  const conclusion = eventMarker < 0 ? "" : text.slice(eventMarker + "{eventName}".length).replace(/^[\s»”"]+/u, "").split("{eventName}").join(eventName);
  return <div style={{ color: textColor, fontSize, textAlign: "center", lineHeight: 1.5, overflowWrap: "anywhere" }}>
    <IntroductionTag className="template-email-introduction" style={{ fontSize: Math.min(fontSize, 24) }}>{introduction}</IntroductionTag>
    <div className="template-email-event-name" style={{ fontSize: Math.max(fontSize * 1.2, 24) }}>{eventName}</div>
    {conclusion && <div className="template-email-conclusion">{conclusion}</div>}
  </div>;
};
