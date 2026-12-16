import { redirect } from "@sveltejs/kit";
import type { PageLoad } from "./$types";

export const load: PageLoad = ({ url, params }) => {
  const query = new URLSearchParams(url.search);
  query.set("register", params.role === "teacher" ? "teacher" : "student");
  redirect(307, "/login?" + query);
};
